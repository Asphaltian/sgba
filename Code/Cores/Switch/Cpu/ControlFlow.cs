namespace Emulotl.Switch;

public sealed class ControlFlow
{
	private const int None = -1;

	private readonly BasicBlock[] _blocks;
	private readonly int[][] _next;
	private readonly int[] _order;
	private readonly int[] _parents;
	private readonly int[] _incoming;
	private readonly bool[] _isPlaced;
	private readonly HashSet<int> _roots = [0];
	private readonly Dictionary<int, HashSet<int>> _loops = new();
	private readonly List<int>[] _after;
	private readonly List<int>[] _beyond;
	private List<int> _sequence;

	public List<int> Entries { get; } = new();

	public ControlFlow( BasicBlock[] blocks )
	{
		_blocks = blocks;
		_next = new int[blocks.Length][];
		_order = new int[blocks.Length];
		_parents = new int[blocks.Length];
		_incoming = new int[blocks.Length];
		_isPlaced = new bool[blocks.Length];
		_after = new List<int>[blocks.Length];
		_beyond = new List<int>[blocks.Length];
		for ( int i = 0; i < blocks.Length; i++ )
		{
			_after[i] = new();
			_beyond[i] = new();
			_next[i] = FindNext( blocks[i] );
		}

		do
		{
			Sort();
			FindParents();
		}
		while ( AddSideEntries() );

		FindLoops();
		Place();
	}

	public int Find( ulong address )
	{
		for ( int i = 0; i < _blocks.Length; i++ )
		{
			if ( _blocks[i].Start == address )
				return i;
		}

		return None;
	}

	public bool IsLoop( int block ) => _loops.ContainsKey( block );

	public HashSet<int> GetLoop( int header ) => _loops[header];

	public bool IsNested( int from, int to ) => _parents[to] == from && _order[to] > _order[from] && !_isPlaced[to];

	public List<int> GetAfter( int block ) => _after[block];

	public List<int> GetBeyond( int header ) => _beyond[header];

	private int[] FindNext( BasicBlock block )
	{
		List<int> next = new();
		if ( block.Flow is Flow.Jump or Flow.Conditional )
			Include( block.Insts[^1].Imm );
		if ( block.Flow is Flow.None or Flow.Conditional or Flow.Call )
			Include( block.End );
		return next.ToArray();

		void Include( ulong address )
		{
			int index = Find( address );
			if ( index >= 0 )
				next.Add( index );
		}
	}

	private void Sort()
	{
		bool[] seen = new bool[_blocks.Length];
		_sequence = new();
		Stack<(int Block, int Edge)> open = new();
		foreach ( int root in _roots.OrderDescending() )
		{
			if ( seen[root] )
				continue;

			seen[root] = true;
			open.Push( (root, 0) );
			while ( open.TryPop( out (int Block, int Edge) at ) )
			{
				if ( at.Edge == _next[at.Block].Length )
				{
					_sequence.Add( at.Block );
					continue;
				}

				open.Push( (at.Block, at.Edge + 1) );
				int next = _next[at.Block][at.Edge];
				if ( seen[next] )
					continue;

				seen[next] = true;
				open.Push( (next, 0) );
			}
		}

		_sequence.Reverse();
		for ( int i = 0; i < _sequence.Count; i++ )
			_order[_sequence[i]] = i;
	}

	private void FindParents()
	{
		bool[] isKnown = new bool[_blocks.Length];
		foreach ( int root in _roots )
		{
			_parents[root] = None;
			isKnown[root] = true;
		}

		bool isChanged = true;
		while ( isChanged )
		{
			isChanged = false;
			foreach ( int block in _sequence )
			{
				if ( !isKnown[block] )
					continue;

				foreach ( int next in _next[block] )
				{
					if ( _roots.Contains( next ) )
						continue;

					int parent = isKnown[next] ? Join( _parents[next], block ) : block;
					if ( isKnown[next] && parent == _parents[next] )
						continue;

					isKnown[next] = true;
					_parents[next] = parent;
					isChanged = true;
				}
			}
		}
	}

	private int Join( int a, int b )
	{
		while ( a != b )
		{
			if ( a == None || b == None )
				return None;
			if ( _order[a] > _order[b] )
				a = _parents[a];
			else
				b = _parents[b];
		}

		return a;
	}

	private bool Dominates( int block, int other )
	{
		while ( other != None && other != block )
			other = _parents[other];
		return other == block;
	}

	private bool AddSideEntries()
	{
		int known = _roots.Count;
		for ( int i = 0; i < _blocks.Length; i++ )
		{
			foreach ( int next in _next[i] )
			{
				if ( _order[next] <= _order[i] && !Dominates( next, i ) )
					_roots.Add( next );
			}
		}

		return _roots.Count != known;
	}

	private void FindLoops()
	{
		for ( int i = 0; i < _blocks.Length; i++ )
		{
			foreach ( int next in _next[i] )
			{
				if ( _order[next] > _order[i] )
				{
					_incoming[next]++;
					continue;
				}

				if ( !Dominates( next, i ) )
					continue;

				if ( !_loops.TryGetValue( next, out HashSet<int> loop ) )
					_loops[next] = loop = [next];

				Stack<int> open = new();
				open.Push( i );
				while ( open.TryPop( out int at ) )
				{
					if ( !loop.Add( at ) )
						continue;

					for ( int from = 0; from < _blocks.Length; from++ )
					{
						if ( _next[from].Contains( at ) )
							open.Push( from );
					}
				}
			}
		}
	}

	private void Place()
	{
		foreach ( int block in _sequence )
		{
			int parent = _parents[block];
			if ( parent == None )
			{
				Entries.Add( block );
				_isPlaced[block] = true;
				continue;
			}

			int left = None;
			foreach ( (int header, HashSet<int> loop) in _loops )
			{
				if ( loop.Contains( parent ) && !loop.Contains( block ) && (left == None || loop.Count > _loops[left].Count) )
					left = header;
			}

			if ( left != None )
				_beyond[left].Add( block );
			else if ( _incoming[block] != 1 || IsLoop( block ) )
				_after[parent].Add( block );
			else
				continue;

			_isPlaced[block] = true;
		}

		Entries.Remove( 0 );
		Entries.Insert( 0, 0 );
	}
}
