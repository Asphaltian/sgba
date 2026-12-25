namespace Emulotl.Switch;

public sealed class PageAllocator
{
	private readonly GuestMemory _memory;
	private readonly List<PageRun> _free = new();

	public int FreePages { get; private set; }

	public PageAllocator( GuestMemory memory, params ReadOnlySpan<PageRun> runs )
	{
		_memory = memory;
		foreach ( PageRun run in runs )
		{
			if ( run.Count == 0 )
				continue;

			FreePages += run.Count;
			_free.Add( run );
		}
	}

	public bool TryAllocate( int count, List<PageRun> runs )
	{
		if ( count > FreePages )
			return false;

		FreePages -= count;
		int index = _free.FindIndex( run => run.Count >= count );
		while ( count > 0 )
		{
			int from = index >= 0 ? index : _free.Count - 1;
			PageRun run = _free[from];
			int taken = Math.Min( run.Count, count );
			runs.Add( new PageRun( run.Start, taken ) );
			count -= taken;
			if ( taken == run.Count )
				_free.RemoveAt( from );
			else
				_free[from] = new PageRun( run.Start + taken, run.Count - taken );
		}

		return true;
	}

	public bool TryAllocate( int count, out int start )
	{
		int index = _free.FindIndex( run => run.Count >= count );
		if ( index < 0 )
		{
			start = 0;
			return false;
		}

		PageRun run = _free[index];
		start = run.Start;
		FreePages -= count;
		if ( count == run.Count )
			_free.RemoveAt( index );
		else
			_free[index] = new PageRun( run.Start + count, run.Count - count );
		return true;
	}

	public void Release( PageRun run )
	{
		FreePages += run.Count;
		_memory.GetPages( run.Start << GuestMemory.PageBits, run.Count << GuestMemory.PageBits ).Clear();

		int index = 0;
		while ( index < _free.Count && _free[index].Start < run.Start )
			index++;

		if ( index < _free.Count && run.Start + run.Count == _free[index].Start )
		{
			run = new PageRun( run.Start, run.Count + _free[index].Count );
			_free.RemoveAt( index );
		}

		if ( index > 0 && _free[index - 1].Start + _free[index - 1].Count == run.Start )
			_free[index - 1] = new PageRun( _free[index - 1].Start, _free[index - 1].Count + run.Count );
		else
			_free.Insert( index, run );
	}
}
