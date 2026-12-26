using System.Buffers.Binary;
using System.IO;

namespace Emulotl.Switch;

public readonly record struct IndexRange( int First, int Count, uint Minimum, uint Maximum );

public sealed class BufferCache( HeapAllocator allocator )
{
	private readonly record struct Key( ulong Address, int Length, int Size, int Kind );

	private sealed class Entry
	{
		public ulong Guest;
		public int Mapping = -1;
		public int Changes = -1;
		public int Version = -1;
		public bool IsSettled;
		public long Plan = -1;
		public long Loaded = -1;
		public int Transient;
		public int Persistent = -1;
		public int Size;
		public int Reuses;
		public IndexRange Range;
	}

	private const int ReusesToKeep = 2;
	private const long PlansToLive = 600;
	private const long PlansInFlight = PlanQueue.PlanCount + 2;
	private const int KindPrimitive = 4;
	private const int KindRestart = 1 << 8;
	private const int PageMask = GuestMemory.PageMask;

	private readonly Dictionary<Key, Entry> _entries = new();
	private readonly Dictionary<(Primitive, int), IndexRange> _sequences = new();
	private readonly List<(long Plan, int Start, int Size)> _released = new();
	private readonly SweepQueue<Key> _sweep = new();
	private readonly WrittenBuffers _written = new( allocator );
	private byte[] _bytes = [];
	private uint[] _indices = [];

	public List<PlanStep> Steps => _written.Steps;

	public void Begin( long plan )
	{
		_written.TakeReleased( _released, plan );
		int done = 0;
		while ( done < _released.Count && _released[done].Plan + PlansInFlight <= plan )
		{
			allocator.Release( _released[done].Start, _released[done].Size );
			done++;
		}

		_released.RemoveRange( 0, done );

		_written.Sweep( plan );
		_sweep.Begin();
		while ( _sweep.TryTake( out Key key ) )
		{
			Entry entry = _entries[key];
			if ( entry.Plan + PlansToLive >= plan )
			{
				_sweep.Add( key );
				continue;
			}

			Demote( entry, plan );
			_entries.Remove( key );
		}
	}

	private void Demote( Entry entry, long plan )
	{
		if ( entry.Persistent >= 0 )
			_released.Add( (plan, entry.Persistent, entry.Size) );
		entry.Persistent = -1;
		entry.Reuses = 0;
	}

	public int Get( FramePlan plan, GpuMemory memory, ulong address, int size ) => Get( plan, memory, address, (ulong)size, size );

	public int Get( FramePlan plan, GpuMemory memory, ulong address, ulong available, int size )
	{
		if ( (address & 3) == 0 && _written.IsWritten( address, size ) )
			return _written.Get( plan, memory, address, size );

		int length = (int)Math.Min( available, (ulong)size );
		int words = size + 3 >> 2;
		Entry entry = Find( plan, memory, new Key( address, length, size, 0 ), out bool isCurrent );
		if ( isCurrent )
			return entry.Persistent >= 0 ? entry.Persistent : entry.Transient;

		int at = plan.Reserve( words );
		Span<uint> target = plan.Words.AsSpan( at, words );
		CopyWords( memory, address, length, plan.Words, at );
		target[(length + 3 >> 2)..].Clear();
		if ( entry.Loaded != plan.Number || !target.SequenceEqual( plan.Words.AsSpan( entry.Transient - plan.Start, words ) ) )
			return Finish( plan, entry, at, words );

		plan.Trim( at );
		return entry.Transient;
	}

	public int Copy( FramePlan plan, GpuMemory memory, ulong address, ulong available, int size )
	{
		int words = size + 3 >> 2;
		int length = (int)Math.Min( available, (ulong)size );
		int at = plan.Reserve( words );
		CopyWords( memory, address, length, plan.Words, at );
		plan.Words.AsSpan( at + (length + 3 >> 2), words - (length + 3 >> 2) ).Clear();
		return plan.Start + at;
	}

	public int GetWritten( FramePlan plan, GpuMemory memory, ulong address, int size ) => _written.Get( plan, memory, address, size );

	public bool IsWritten( ulong address, int size ) => _written.IsWritten( address, size );

	public IndexRange GetIndices( FramePlan plan, GpuMemory memory, ulong address, int size, int count, Primitive primitive, bool hasRestart, uint restart )
	{
		int kind = (int)primitive + 1 << KindPrimitive | size | (hasRestart ? KindRestart : 0);
		Entry entry = Find( plan, memory, new Key( address, count * size, count * size, kind ), out bool isCurrent );
		if ( isCurrent )
			return entry.Range with { First = entry.Persistent >= 0 ? entry.Persistent : entry.Transient };

		if ( _bytes.Length < count * size )
			_bytes = new byte[count * size];
		if ( _indices.Length < count )
			_indices = new uint[count];
		memory.Read( address, _bytes.AsSpan( 0, count * size ) );
		IndexConverter.Widen( _bytes, size, _indices.AsSpan( 0, count ) );
		IndexRange range = Convert( plan, _indices.AsSpan( 0, count ), primitive, hasRestart, restart );
		entry.Range = range;
		return range with { First = Finish( plan, entry, range.First - plan.Start, range.Count ) };
	}

	public IndexRange Convert( FramePlan plan, ReadOnlySpan<uint> indices, Primitive primitive, bool hasRestart, uint restart )
	{
		int limit = IndexConverter.GetLimit( primitive, indices.Length );
		int at = plan.Reserve( limit );
		IndexConverter converter = new( plan.Words.AsSpan( at, limit ) );
		converter.Add( primitive, indices, hasRestart, restart );
		plan.Trim( at + converter.Count );
		return new IndexRange( plan.Start + at, converter.Count, converter.Minimum, converter.Maximum );
	}

	public IndexRange GetSequence( FramePlan plan, Primitive primitive, int count )
	{
		int length = primitive == Primitive.LineLoop ? count : 1 << 32 - System.Numerics.BitOperations.LeadingZeroCount( (uint)Math.Max( count - 1, 255 ) );
		int used = GetSequenceLength( primitive, count );
		uint maximum = (uint)count - 1;
		if ( _sequences.TryGetValue( (primitive, length), out IndexRange range ) )
			return range with { Count = used, Maximum = maximum };

		int limit = IndexConverter.GetLimit( primitive, length );
		if ( !plan.HasSpace( limit ) || !allocator.TryAllocate( limit, out int start ) )
			throw new InvalidDataException( "No space for a vertex sequence" );

		int at = plan.Reserve( limit );
		IndexConverter converter = new( plan.Words.AsSpan( at, limit ) );
		converter.AddSequence( primitive, length );
		plan.Copies.Add( new HeapCopy( at, converter.Count, start ) );
		range = new IndexRange( start, converter.Count, 0, maximum );
		_sequences[(primitive, length)] = range;
		return range with { Count = used };
	}

	private static int GetSequenceLength( Primitive primitive, int count ) => primitive switch
	{
		Primitive.Points => count * IndexConverter.IndicesPerPoint,
		Primitive.PointList => count,
		Primitive.Lines => count & ~1,
		Primitive.LineLoop => count > 2 ? count * 2 : Math.Max( count - 1, 0 ) * 2,
		Primitive.LineStrip => Math.Max( count - 1, 0 ) * 2,
		Primitive.Triangles => count / 3 * 3,
		Primitive.TriangleStrip or Primitive.TriangleFan or Primitive.Polygon => Math.Max( count - 2, 0 ) * 3,
		Primitive.Quads => count / 4 * 6,
		Primitive.QuadStrip => Math.Max( count / 2 - 1, 0 ) * 6,
		Primitive.LinesAdjacency => count / 4 * 2,
		Primitive.LineStripAdjacency => Math.Max( count - 3, 0 ) * 2,
		Primitive.TrianglesAdjacency => count / 6 * 3,
		Primitive.TriangleStripAdjacency => Math.Max( count / 2 - 2, 0 ) * 3,
		_ => 0,
	};

	private Entry Find( FramePlan plan, GpuMemory memory, Key key, out bool isCurrent )
	{
		if ( !_entries.TryGetValue( key, out Entry entry ) )
		{
			_entries[key] = entry = new Entry();
			_sweep.Add( key );
		}

		bool isNewPlan = entry.Plan != plan.Number;
		entry.Plan = plan.Number;
		if ( entry.Mapping != memory.Version )
		{
			entry.Mapping = memory.Version;
			memory.TryTranslate( key.Address, out ulong guest );
			if ( guest != entry.Guest )
				entry.Version = -1;
			entry.Guest = guest;
			entry.Changes = -1;
		}

		bool isUnchanged = true;
		bool isComplete = true;
		if ( entry.Changes != memory.Changes || !entry.IsSettled )
		{
			int version = Watch( memory, key.Address, (ulong)key.Length );
			bool isSettled = memory.Guest.IsSettled( version );
			isUnchanged = version == entry.Version;
			isComplete = isUnchanged && isSettled == entry.IsSettled;
			entry.Version = version;
			entry.IsSettled = isSettled;
			entry.Changes = memory.Changes;
		}

		if ( !isUnchanged )
			Demote( entry, plan.Number );
		else if ( isNewPlan )
			entry.Reuses++;

		isCurrent = isComplete && (entry.Persistent >= 0 || entry.Loaded == plan.Number);
		return entry;
	}

	public static int Watch( GpuMemory memory, ulong address, ulong size )
	{
		int version = 0;
		ulong end = address + size;
		while ( address < end )
		{
			ulong length = Math.Min( end - address, GuestMemory.PageSize - (address & PageMask) );
			if ( memory.TryTranslate( address, out ulong guest ) && memory.Guest.IsMapped( guest ) )
				version = Math.Max( version, memory.Guest.Watch( guest, length ) );
			address += length;
		}

		return version;
	}

	private int Finish( FramePlan plan, Entry entry, int at, int words )
	{
		entry.Transient = plan.Start + at;
		entry.Loaded = plan.Number;
		if ( entry.Reuses < ReusesToKeep || !entry.IsSettled || words == 0 || !allocator.TryAllocate( words, out int start ) )
			return entry.Transient;

		entry.Persistent = start;
		entry.Size = words;
		plan.Copies.Add( new HeapCopy( at, words, start ) );
		return start;
	}

	private static void CopyWords( GpuMemory memory, ulong address, int size, uint[] target, int start )
	{
		int count = size >> 2;
		if ( (address & 3) == 0 )
		{
			memory.ReadWords( address, target, start, count );
		}
		else
		{
			for ( int i = 0; i < count; i++ )
				target[start + i] = ReadUnaligned( memory, address + (ulong)i * 4, 4 );
		}

		if ( (size & 3) != 0 )
			target[start + count] = ReadUnaligned( memory, address + (ulong)count * 4, size & 3 );
	}

	private static uint ReadUnaligned( GpuMemory memory, ulong address, int size )
	{
		Span<byte> bytes = stackalloc byte[4];
		bytes.Clear();
		memory.Read( address, bytes[..size] );
		return BinaryPrimitives.ReadUInt32LittleEndian( bytes );
	}
}
