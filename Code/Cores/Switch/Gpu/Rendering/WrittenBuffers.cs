using System.IO;

namespace Emulotl.Switch;

public sealed class WrittenBuffers( HeapAllocator allocator )
{
	private sealed class Region
	{
		public GpuMemory Memory { get; init; }
		public ulong Start { get; init; }
		public ulong End { get; init; }
		public int Place { get; init; }
		public uint[] Guest { get; init; }
		public int Version { get; set; }
		public int Changes { get; set; }
		public long Plan { get; set; }

		public int IndexOf( ulong address ) => (int)(address - Start >> 2);
	}

	private const uint Overwritten = 0x5A5A5A;
	private const long PlansToLive = 600;
	private const int WordsToKeep = 16 << 20;

	private readonly List<Region> _regions = new();
	private readonly List<Region> _overlaps = new();
	private readonly List<(int Start, int Size)> _released = new();
	private ulong _lowest = ulong.MaxValue;
	private ulong _highest;
	private int _words;

	public List<PlanStep> Steps { get; } = new();

	public bool IsWritten( ulong address, int size )
	{
		ulong end = address + (ulong)size;
		if ( address >= _highest || end <= _lowest )
			return false;

		foreach ( Region region in _regions )
		{
			if ( address < region.End && end > region.Start )
				return true;
		}

		return false;
	}

	public int Get( FramePlan plan, GpuMemory memory, ulong address, int size )
	{
		Region region = Find( plan, memory, address, size );
		return region.Place + region.IndexOf( address );
	}

	public int Overwrite( FramePlan plan, GpuMemory memory, ulong address, int size )
	{
		Region region = Find( plan, memory, address, size );
		int index = region.IndexOf( address );
		region.Guest.AsSpan( index, size >> 2 ).Fill( Overwritten );
		memory.FillUnseen( address, size >> 2, Overwritten );
		return region.Place + index;
	}

	private Region Find( FramePlan plan, GpuMemory memory, ulong address, int size )
	{
		ulong start = address & ~3ul;
		ulong end = address + (ulong)size + 3 & ~3ul;
		_overlaps.Clear();
		foreach ( Region region in _regions )
		{
			if ( start < region.End && end > region.Start )
				_overlaps.Add( region );
		}

		Region found = _overlaps.Count == 1 && _overlaps[0].Start <= start && _overlaps[0].End >= end ? _overlaps[0] : Merge( plan, memory, start, end );
		foreach ( Region region in _overlaps )
			Refresh( plan, memory, region );
		if ( _overlaps.Count == 0 || found != _overlaps[0] )
			Replace( found );
		found.Plan = plan.Number;
		return found;
	}

	private Region Merge( FramePlan plan, GpuMemory memory, ulong start, ulong end )
	{
		foreach ( Region region in _overlaps )
		{
			start = Math.Min( start, region.Start );
			end = Math.Max( end, region.End );
		}

		int words = (int)(end - start >> 2);
		if ( !plan.HasSpace( words ) || !allocator.TryAllocate( words, out int place ) )
			throw new InvalidDataException( "No space for a buffer written by a shader" );

		int version = BufferCache.Watch( memory, start, end - start );
		memory.Guest.Settle( version );
		int at = plan.Reserve( words );
		memory.ReadWords( start, plan.Words, at, words );
		plan.Copies.Add( new HeapCopy( at, words, place ) );
		return new Region { Memory = memory, Start = start, End = end, Place = place, Guest = plan.Words.AsSpan( at, words ).ToArray(), Version = version, Changes = memory.Changes };
	}

	private void Refresh( FramePlan plan, GpuMemory memory, Region region )
	{
		if ( region.Changes == memory.Changes )
			return;

		int version = BufferCache.Watch( memory, region.Start, region.End - region.Start );
		region.Changes = memory.Changes;
		if ( version == region.Version )
			return;

		region.Version = version;
		memory.Guest.Settle( version );
		int words = region.Guest.Length;
		if ( !plan.HasSpace( words * 3 ) )
			throw new InvalidDataException( "No space for changes to a buffer written by a shader" );

		int at = plan.Reserve( words * 2 );
		int copy = plan.Reserve( words );
		Span<uint> changes = plan.Words.AsSpan( at, words * 2 );
		Span<uint> current = plan.Words.AsSpan( copy, words );
		memory.ReadWords( region.Start, plan.Words, copy, words );
		int count = 0;
		for ( int i = 0; i < words; i++ )
		{
			if ( current[i] == region.Guest[i] )
				continue;

			region.Guest[i] = current[i];
			changes[count * 2] = (uint)i;
			changes[count * 2 + 1] = current[i];
			count++;
		}

		plan.Trim( at + count * 2 );
		if ( count > 0 )
			Steps.Add( new PlanStep { Kind = PlanStepKind.PatchWords, First = plan.Start + at, Place = region.Place, Count = count } );
	}

	private void Replace( Region merged )
	{
		foreach ( Region region in _overlaps )
		{
			Steps.Add( new PlanStep { Kind = PlanStepKind.CopyWords, First = region.Place, Place = merged.Place + (int)(region.Start - merged.Start >> 2), Count = region.Guest.Length } );
			Remove( region );
		}

		_regions.Add( merged );
		_words += merged.Guest.Length;
		_lowest = Math.Min( _lowest, merged.Start );
		_highest = Math.Max( _highest, merged.End );
	}

	private void Remove( Region region )
	{
		_regions.Remove( region );
		_words -= region.Guest.Length;
		_released.Add( (region.Place, region.Guest.Length) );
	}

	public void TakeReleased( List<(long Plan, int Start, int Size)> released, long plan )
	{
		foreach ( (int start, int size) in _released )
			released.Add( (plan, start, size) );
		_released.Clear();
	}

	private static bool IsCurrent( Region region )
		=> region.Changes == region.Memory.Changes || BufferCache.Watch( region.Memory, region.Start, region.End - region.Start ) == region.Version;

	public void Sweep( long plan )
	{
		if ( _regions.Count == 0 )
			return;

		Region next = _regions[(int)(plan % _regions.Count)];
		if ( next.Plan + PlansToLive >= plan || _words <= WordsToKeep && IsCurrent( next ) )
			return;

		Remove( next );
		_lowest = ulong.MaxValue;
		_highest = 0;
		foreach ( Region region in _regions )
		{
			_lowest = Math.Min( _lowest, region.Start );
			_highest = Math.Max( _highest, region.End );
		}
	}
}
