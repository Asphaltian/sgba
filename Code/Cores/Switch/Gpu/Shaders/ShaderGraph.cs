using System.IO;

namespace Emulotl.Switch;

public sealed class ShaderGraph
{
	private const int MaximumBlocks = 4096;
	private const int BundleMask = 0x1F;
	private const int TableSlot = 1;

	private readonly IShaderCode _code;
	private readonly HashSet<int> _leaders = new();
	private readonly Dictionary<(int, ReturnPoint), ShaderBlock> _blocks = new();
	private readonly Queue<ShaderBlock> _pending = new();
	private readonly Queue<ShaderInstruction> _unknownJumps = new();
	private readonly Dictionary<int, uint[]> _tables = new();

	public ShaderBlock Entry { get; private set; }
	public ShaderBlock Exit { get; } = new() { Address = -1 };
	public List<ShaderBlock> Ordered { get; } = new();

	public ShaderGraph( IShaderCode code )
	{
		_code = code;

		FindLeaders();
		Entry = GetBlock( SkipSchedule( 0 ), null );
		while ( _pending.TryDequeue( out ShaderBlock block ) )
			Fill( block );

		Sort();
		FindDominators();
		FindLoops();
		BuildTree();
	}

	private static int SkipSchedule( int address ) => (address & BundleMask) == 0 ? address + ShaderInstruction.Size : address;

	private static int GetTarget( in ShaderInstruction instruction, uint offset = 0 ) => SkipSchedule( instruction.Target + (int)offset );

	private ShaderInstruction Fetch( ref int address )
	{
		ShaderInstruction instruction = ShaderDecoder.Decode( address, _code.Read( address ) );
		address = SkipSchedule( address + ShaderInstruction.Size );
		return instruction;
	}

	private static bool IsConditional( in ShaderInstruction instruction ) => instruction.IsConditional || instruction.Field( 0, 5 ) != (int)ShaderCondition.Always;

	private static bool EndsBlock( in ShaderInstruction instruction ) => instruction.Operation
		is ShaderOperation.Bra or ShaderOperation.Brk or ShaderOperation.Brx or ShaderOperation.Cal
		or ShaderOperation.Cont or ShaderOperation.Exit or ShaderOperation.Ret or ShaderOperation.Sync;

	private static bool HasTarget( in ShaderInstruction instruction ) => instruction.Operation
		is ShaderOperation.Bra or ShaderOperation.Cal or ShaderOperation.Ssy or ShaderOperation.Pbk or ShaderOperation.Pcnt;

	private void FindLeaders()
	{
		HashSet<int> visited = new();
		Stack<int> pending = new();
		pending.Push( SkipSchedule( 0 ) );

		while ( pending.Count > 0 )
		{
			while ( pending.TryPop( out int address ) )
				FindLeaders( address, visited, pending );
			ReadTables( visited, pending );
		}
	}

	private void FindLeaders( int address, HashSet<int> visited, Stack<int> pending )
	{
		while ( visited.Add( address ) )
		{
			ShaderInstruction instruction = Fetch( ref address );
			if ( HasTarget( instruction ) && _leaders.Add( GetTarget( instruction ) ) )
				pending.Push( GetTarget( instruction ) );
			if ( instruction.Operation == ShaderOperation.Brx )
				_unknownJumps.Enqueue( instruction );

			if ( !EndsBlock( instruction ) )
				continue;

			_leaders.Add( address );
			if ( IsLast( instruction ) )
				break;
		}
	}

	private static bool IsLast( in ShaderInstruction instruction ) => EndsBlock( instruction ) && instruction.Operation != ShaderOperation.Cal && !IsConditional( instruction );

	private void ReadTables( HashSet<int> visited, Stack<int> pending )
	{
		if ( _unknownJumps.Count == 0 )
			return;

		Dictionary<int, List<ShaderInstruction>> sources = FindSources( visited );
		while ( _unknownJumps.TryDequeue( out ShaderInstruction jump ) )
		{
			uint[] offsets = _tables[jump.Address] = ReadTable( jump, sources );
			foreach ( uint offset in offsets )
			{
				if ( _leaders.Add( GetTarget( jump, offset ) ) )
					pending.Push( GetTarget( jump, offset ) );
			}
		}
	}

	private Dictionary<int, List<ShaderInstruction>> FindSources( HashSet<int> visited )
	{
		Dictionary<int, List<ShaderInstruction>> sources = new();
		foreach ( int start in visited )
		{
			int address = start;
			ShaderInstruction instruction = Fetch( ref address );
			if ( !IsLast( instruction ) )
				Add( address, instruction );
			if ( instruction.Operation is ShaderOperation.Bra or ShaderOperation.Cal )
				Add( GetTarget( instruction ), instruction );
			foreach ( uint offset in _tables.GetValueOrDefault( start, [] ) )
				Add( GetTarget( instruction, offset ), instruction );
		}

		return sources;

		void Add( int target, in ShaderInstruction source )
		{
			if ( !sources.TryGetValue( target, out List<ShaderInstruction> list ) )
				sources[target] = list = new();
			list.Add( source );
		}
	}

	private uint[] ReadTable( in ShaderInstruction jump, Dictionary<int, List<ShaderInstruction>> sources )
	{
		const int EntryShift = 2;

		ShaderInstruction load = FindWrite( jump, sources );
		ShaderInstruction scale = FindWrite( load, sources );
		ShaderInstruction limit = FindWrite( scale, sources );
		bool isTable = load.Operation == ShaderOperation.Ldc && load.Field( 36, 5 ) == TableSlot && load.Field( 44, 2 ) == 0
			&& scale is { Operation: ShaderOperation.Shl, Form: OperandForm.Immediate, Immediate20: EntryShift }
			&& limit is { Operation: ShaderOperation.Imnmx, Form: OperandForm.Immediate } && !limit.Has( 48 ) && limit.Field( 39, 4 ) == ShaderInstruction.TruePredicate;
		if ( !isTable )
			throw new InvalidDataException( "The shader jumps through an unknown table" );

		uint[] offsets = new uint[limit.Immediate20 + 1];
		for ( int i = 0; i < offsets.Length; i++ )
			offsets[i] = _code.ReadConstant( load.Field( 20, 16 ) + (i << EntryShift) );
		return offsets.Distinct().ToArray();
	}

	private static ShaderInstruction FindWrite( in ShaderInstruction reader, Dictionary<int, List<ShaderInstruction>> sources )
	{
		HashSet<int> visited = new();
		Queue<int> pending = new();
		pending.Enqueue( reader.Address );
		while ( pending.TryDequeue( out int address ) )
		{
			foreach ( ShaderInstruction source in sources.GetValueOrDefault( address, [] ) )
			{
				if ( !visited.Add( source.Address ) )
					continue;
				if ( source.WritesRegister && !EndsBlock( source ) && source.Rd == reader.Ra )
					return source;
				pending.Enqueue( source.Address );
			}
		}

		return default;
	}

	private ShaderBlock GetBlock( int address, ReturnPoint returns )
	{
		if ( _blocks.TryGetValue( (address, returns), out ShaderBlock block ) )
			return block;

		if ( _blocks.Count == MaximumBlocks )
			throw new InvalidDataException( "The shader has too many blocks" );

		block = new ShaderBlock { Address = address, Returns = returns };
		_blocks[(address, returns)] = block;
		_pending.Enqueue( block );
		return block;
	}

	private ShaderBlock Return( ReturnPoint returns, ReturnKind kind )
	{
		while ( returns is not null && returns.Kind != kind )
			returns = returns.Parent;
		return returns is null ? Exit : GetBlock( returns.Address, returns.Parent );
	}

	private void Fill( ShaderBlock block )
	{
		int address = block.Address;
		ReturnPoint returns = block.Returns;

		while ( block.Taken is null )
		{
			ShaderInstruction instruction = Fetch( ref address );
			switch ( instruction.Operation )
			{
				case ShaderOperation.Ssy:
					returns = new ReturnPoint( ReturnKind.Synchronize, GetTarget( instruction ), returns );
					break;
				case ShaderOperation.Pbk:
					returns = new ReturnPoint( ReturnKind.Break, GetTarget( instruction ), returns );
					break;
				case ShaderOperation.Pcnt:
					returns = new ReturnPoint( ReturnKind.Continue, GetTarget( instruction ), returns );
					break;
				case var _ when EndsBlock( instruction ):
					End( block, instruction, address, returns );
					break;
				default:
					block.Instructions.Add( instruction );
					break;
			}

			if ( _leaders.Contains( address ) )
				block.Taken ??= GetBlock( address, returns );
		}

		if ( block.Next == block.Taken )
			block.Next = null;

		block.Taken.Sources.Add( block );
		block.Next?.Sources.Add( block );
	}

	private void End( ShaderBlock block, in ShaderInstruction instruction, int address, ReturnPoint returns )
	{
		block.Taken = instruction.Operation switch
		{
			ShaderOperation.Bra => GetBlock( GetTarget( instruction ), returns ),
			ShaderOperation.Cal => GetBlock( GetTarget( instruction ), new ReturnPoint( ReturnKind.Call, address, returns ) ),
			ShaderOperation.Sync => Return( returns, ReturnKind.Synchronize ),
			ShaderOperation.Brk => Return( returns, ReturnKind.Break ),
			ShaderOperation.Cont => Return( returns, ReturnKind.Continue ),
			ShaderOperation.Ret => Return( returns, ReturnKind.Call ),
			ShaderOperation.Exit => Exit,
			_ => Select( instruction, returns ),
		};

		bool isConditional = instruction.Operation == ShaderOperation.Cal ? instruction.IsConditional : IsConditional( instruction );
		if ( !isConditional )
			return;

		block.Branch = instruction;
		block.Next = GetBlock( address, returns );
	}

	private ShaderBlock Select( in ShaderInstruction jump, ReturnPoint returns )
	{
		uint[] offsets = _tables[jump.Address];
		ShaderBlock next = GetBlock( GetTarget( jump, offsets[^1] ), returns );
		for ( int i = offsets.Length - 2; i >= 0; i-- )
		{
			ShaderBlock target = GetBlock( GetTarget( jump, offsets[i] ), returns );
			if ( target == next )
				continue;

			ShaderBlock block = new() { Address = jump.Address, Returns = returns, Branch = jump, Selector = offsets[i], Taken = target, Next = next };
			target.Sources.Add( block );
			next.Sources.Add( block );
			next = block;
		}

		return next;
	}

	private void Sort()
	{
		HashSet<ShaderBlock> visited = new() { Entry };
		Stack<(ShaderBlock Block, int Step)> path = new();
		path.Push( (Entry, 0) );

		while ( path.TryPop( out var top ) )
		{
			if ( top.Step == 2 )
			{
				Ordered.Add( top.Block );
				continue;
			}

			path.Push( (top.Block, top.Step + 1) );
			ShaderBlock next = top.Step == 0 ? top.Block.Taken : top.Block.Next;
			if ( next is not null && visited.Add( next ) )
				path.Push( (next, 0) );
		}

		Ordered.Reverse();
		for ( int i = 0; i < Ordered.Count; i++ )
			Ordered[i].Order = i;
	}

	private void FindDominators()
	{
		Entry.Dominator = Entry;
		bool hasChanged = true;
		while ( hasChanged )
		{
			hasChanged = false;
			for ( int i = 1; i < Ordered.Count; i++ )
			{
				ShaderBlock block = Ordered[i];
				ShaderBlock dominator = null;
				foreach ( ShaderBlock source in block.Sources )
				{
					if ( source.Dominator is not null )
						dominator = dominator is null ? source : Meet( dominator, source );
				}

				hasChanged |= block.Dominator != dominator;
				block.Dominator = dominator;
			}
		}

		Entry.Dominator = null;
	}

	private static ShaderBlock Meet( ShaderBlock first, ShaderBlock second )
	{
		while ( first != second )
		{
			while ( first.Order > second.Order )
				first = first.Dominator;
			while ( second.Order > first.Order )
				second = second.Dominator;
		}

		return first;
	}

	private void FindLoops()
	{
		List<ShaderLoop> loops = new();
		foreach ( ShaderBlock header in Ordered )
		{
			ShaderLoop loop = null;
			foreach ( ShaderBlock source in header.Sources )
			{
				if ( source.Order < header.Order )
					continue;
				if ( !source.IsDominatedBy( header ) )
					throw new InvalidDataException( "The shader has a loop with two entries" );

				loop ??= new ShaderLoop { Header = header };
				Collect( loop, source );
			}

			if ( loop is not null )
				loops.Add( loop );
		}

		foreach ( ShaderLoop loop in loops )
		{
			loop.Parent = loop.Header.Loop;
			foreach ( ShaderBlock block in loop.Blocks )
				block.Loop = loop;
		}
	}

	private static void Collect( ShaderLoop loop, ShaderBlock last )
	{
		loop.Blocks.Add( loop.Header );
		Stack<ShaderBlock> pending = new();
		pending.Push( last );
		while ( pending.TryPop( out ShaderBlock block ) )
		{
			if ( !loop.Blocks.Add( block ) )
				continue;
			foreach ( ShaderBlock source in block.Sources )
				pending.Push( source );
		}
	}

	public void FindLiveRegisters()
	{
		bool hasChanged = true;
		while ( hasChanged )
		{
			hasChanged = false;
			for ( int i = Ordered.Count - 1; i >= 0; i-- )
			{
				ShaderBlock block = Ordered[i];
				RegisterSet live = default;
				if ( block.Taken is not null )
					live.Add( GetLiveBefore( block.Taken ) );
				if ( block.Next is not null )
					live.Add( GetLiveBefore( block.Next ) );

				hasChanged |= !live.Equals( block.LiveAfter );
				block.LiveAfter = live;
			}
		}
	}

	private static RegisterSet GetLiveBefore( ShaderBlock block )
	{
		RegisterSet live = block.LiveAfter.Without( block.Defined );
		live.Add( block.Used );
		return live;
	}

	private void BuildTree()
	{
		for ( int i = 1; i < Ordered.Count; i++ )
		{
			ShaderBlock block = Ordered[i];
			ShaderBlock parent = block.Dominator;
			for ( ShaderLoop loop = parent.Loop; loop is not null; loop = loop.Parent )
			{
				if ( !block.IsInside( loop ) )
					parent = loop.Header;
			}

			parent.Children.Add( block );
		}
	}
}
