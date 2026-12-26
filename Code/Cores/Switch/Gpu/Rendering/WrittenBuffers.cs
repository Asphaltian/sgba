using System.IO;

namespace Emulotl.Switch;

public sealed class WrittenBuffers( HeapAllocator allocator )
{
	private sealed class Region
	{
		public GpuMemory Memory { get; init; }
		public ulong Start { get; init; }
		public ulong End { get; init; }
		public (ulong Guest, int Size, int Index)[] Pages { get; init; }
		public int Place { get; init; }
		public int Version { get; set; }
		public int Changes { get; set; }
		public long Plan { get; set; }

		public int Words => IndexOf( End );

		public int IndexOf( ulong address ) => (int)(address - Start >> 2);
	}

	private const long PlansToLive = 600;
	private const int WordsToKeep = 16 << 20;

	private readonly List<Region> _regions = new();
	private readonly List<Region> _overlaps = new();
	private readonly List<(int Start, int Size)> _released = new();
	private readonly List<int> _writes = new();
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

		foreach ( Region region in _overlaps )
			Refresh( plan, memory, region );
		Region found = _overlaps.Count == 1 && _overlaps[0].Start <= start && _overlaps[0].End >= end ? _overlaps[0] : Merge( plan, memory, start, end );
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

		Region merged = new() { Memory = memory, Start = start, End = end, Place = place, Pages = [.. FindPages( memory, start, end )], Changes = memory.Changes };
		foreach ( (ulong guest, _, _) in merged.Pages )
			memory.Guest.Track( guest );
		merged.Version = BufferCache.Watch( memory, start, end - start );
		TakeWrites( merged );
		memory.Guest.Settle( merged.Version );
		int at = plan.Reserve( words );
		memory.ReadWords( start, plan.Words, at, words );
		plan.Copies.Add( new HeapCopy( at, words, place ) );
		return merged;
	}

	private static IEnumerable<(ulong Guest, int Size, int Index)> FindPages( GpuMemory memory, ulong start, ulong end )
	{
		for ( ulong at = start; at < end; )
		{
			int size = (int)Math.Min( end - at, GuestMemory.PageSize - (at & GuestMemory.PageMask) );
			if ( memory.TryTranslate( at, out ulong guest ) && memory.Guest.IsMapped( guest ) )
				yield return (guest, size, (int)(at - start >> 2));
			at += (ulong)size;
		}
	}

	private void TakeWrites( Region region )
	{
		_writes.Clear();
		foreach ( (ulong guest, int size, int index) in region.Pages )
			region.Memory.Guest.TakeWrites( guest, size, index, _writes );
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
		TakeWrites( region );
		if ( _writes.Count == 0 )
			return;

		memory.Guest.Settle( version );
		if ( !plan.HasSpace( _writes.Count * 2 ) )
			throw new InvalidDataException( "No space for changes to a buffer written by a shader" );

		int at = plan.Reserve( _writes.Count * 2 );
		Span<uint> changes = plan.Words.AsSpan( at, _writes.Count * 2 );
		for ( int i = 0; i < _writes.Count; i++ )
		{
			changes[i * 2] = (uint)_writes[i];
			changes[i * 2 + 1] = memory.Read32( region.Start + (ulong)_writes[i] * sizeof( uint ) );
		}

		Steps.Add( new PlanStep { Kind = PlanStepKind.PatchWords, First = plan.Start + at, Place = region.Place, Count = _writes.Count } );
	}

	private void Replace( Region merged )
	{
		foreach ( Region region in _overlaps )
		{
			Steps.Add( new PlanStep { Kind = PlanStepKind.CopyWords, First = region.Place, Place = merged.Place + (int)(region.Start - merged.Start >> 2), Count = region.Words } );
			Remove( region );
		}

		_regions.Add( merged );
		_words += merged.Words;
		_lowest = Math.Min( _lowest, merged.Start );
		_highest = Math.Max( _highest, merged.End );
	}

	private void Remove( Region region )
	{
		_regions.Remove( region );
		_words -= region.Words;
		_released.Add( (region.Place, region.Words) );
		foreach ( (ulong guest, _, _) in region.Pages )
			region.Memory.Guest.Untrack( guest );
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
