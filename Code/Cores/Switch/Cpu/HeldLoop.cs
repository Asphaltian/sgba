namespace Emulotl.Switch;

public sealed class HeldLoop
{
	public const int MaxLength = 96;

	private const int SlotCount = 16;
	private const int RegisterCount = 32;

	private static readonly Type[] _integerSlots =
	[
		typeof( HolderX0<> ), typeof( HolderX1<> ), typeof( HolderX2<> ), typeof( HolderX3<> ),
		typeof( HolderX4<> ), typeof( HolderX5<> ), typeof( HolderX6<> ), typeof( HolderX7<> ),
		typeof( HolderX8<> ), typeof( HolderX9<> ), typeof( HolderX10<> ), typeof( HolderX11<> ),
		typeof( HolderX12<> ), typeof( HolderX13<> ), typeof( HolderX14<> ), typeof( HolderX15<> ),
	];

	private static readonly Type[] _floatSlots =
	[
		typeof( HolderS0<> ), typeof( HolderS1<> ), typeof( HolderS2<> ), typeof( HolderS3<> ),
		typeof( HolderS4<> ), typeof( HolderS5<> ), typeof( HolderS6<> ), typeof( HolderS7<> ),
		typeof( HolderS8<> ), typeof( HolderS9<> ), typeof( HolderS10<> ), typeof( HolderS11<> ),
		typeof( HolderS12<> ), typeof( HolderS13<> ), typeof( HolderS14<> ), typeof( HolderS15<> ),
	];

	[SkipHotload]
	private static readonly HashSet<Type> _integerNodes =
	[
		typeof( Add<,,,,> ), typeof( Sub<,,,,> ), typeof( AddCarry<,,,,> ), typeof( Logic<,,,,,> ), typeof( SetValue<,,> ), typeof( MoveKeep<,,,> ),
		typeof( BitfieldExtract<,,,,,> ), typeof( BitfieldInsert<,,,,> ), typeof( Extract<,,,,> ), typeof( ShiftVariable<,,,,> ), typeof( Divide<,,,,> ),
		typeof( MultiplyAdd<,,,,,> ), typeof( MultiplyLong<,,,,,> ), typeof( MultiplyHigh<,,,> ), typeof( BitUnary<,,,> ), typeof( Select<,,,,,,> ),
		typeof( CompareIf<,,,,,> ), typeof( Load<,,,,> ), typeof( LoadAcquire<,,> ), typeof( Store<,,> ), typeof( LoadPair<,,,,> ), typeof( StorePair<,,,> ),
		typeof( RegisterZero<,> ), typeof( BitClear<,> ), typeof( RegValue<> ), typeof( ShiftedValue<,,,> ), typeof( ExtendedValue<,,> ), typeof( AtOffset<,> ),
		typeof( BeforeIndex<,> ), typeof( AfterIndex<,> ), typeof( AtRegister<,> ),
	];

	[SkipHotload]
	private static readonly HashSet<Type> _readingNodes =
	[
		typeof( Store<,,> ), typeof( StorePair<,,,> ), typeof( StoreVector<,,> ), typeof( StoreVectorPair<,,,> ), typeof( RegisterZero<,> ),
		typeof( BitClear<,> ),
	];

	[SkipHotload]
	private static readonly Dictionary<Type, (Type Definition, int Lane)> _singleForms = new()
	{
		[typeof( ScalarFloat<,,,,> )] = (typeof( SingleFloat<,,,> ), 1),
		[typeof( FloatMulAdd4<,,,,,,> )] = (typeof( SingleMulAdd<,,,,,> ), 2),
		[typeof( LoadVector<,,> )] = (typeof( LoadSingle<,> ), 0),
		[typeof( StoreVector<,,> )] = (typeof( StoreSingle<,> ), 0),
		[typeof( LoadVectorPair<,,,> )] = (typeof( LoadSinglePair<,,> ), 0),
		[typeof( StoreVectorPair<,,,> )] = (typeof( StoreSinglePair<,,> ), 0),
	};

	private enum Kind
	{
		Unknown,
		Integer,
		Float,
	}

	private readonly BasicBlock[] _blocks;
	private readonly Type[] _integers = new Type[RegisterCount];
	private readonly Type[] _floats = new Type[RegisterCount];
	private readonly List<(int Target, int Source)> _copies = new();
	private readonly uint[] _written;
	private uint _usedIntegers;
	private uint _usedFloats;
	private uint _changedIntegers;
	private uint _changedFloats;
	private uint _copied;
	private uint _blockedIntegers;
	private uint _blockedFloats;

	public bool IsUseful => (_usedIntegers | _usedFloats) != 0;

	public HeldLoop( BasicBlock[] blocks )
	{
		_blocks = blocks;
		_written = new uint[blocks.Length];
		for ( int i = 0; i < blocks.Length; i++ )
		{
			_changedFloats = 0;
			foreach ( ref readonly Inst inst in blocks[i].Insts.AsSpan() )
				Visit( inst.Op.Type, inst, false );
			_written[i] = _changedFloats;
		}

		foreach ( uint written in _written )
			_changedFloats |= written;
		for ( int pass = 0; pass < _copies.Count; pass++ )
		{
			foreach ( (int target, int source) in _copies )
			{
				if ( (_blockedFloats >> source & 1) != 0 )
					_blockedFloats |= 1u << target;
			}
		}

		_usedIntegers = Assign( _usedIntegers & ~_blockedIntegers, _integers, _integerSlots );
		_usedFloats = Assign( _usedFloats & ~_blockedFloats, _floats, _floatSlots );
	}

	private static bool Follows( BasicBlock block, BasicBlock next ) => block.Flow switch
	{
		Flow.Jump => block.Insts[^1].Imm == next.Start,
		Flow.Conditional => block.Insts[^1].Imm == next.Start || block.End == next.Start,
		Flow.None or Flow.Call => block.End == next.Start,
		_ => false,
	};

	private static uint Assign( uint registers, Type[] slots, Type[] holders )
	{
		uint held = 0;
		int slot = 0;
		for ( int register = 0; register < RegisterCount && slot < SlotCount; register++ )
		{
			if ( (registers >> register & 1) == 0 )
				continue;

			slots[register] = TypeTree.Make( holders[slot++], typeof( Held ) );
			held |= 1u << register;
		}

		return held;
	}

	private void Visit( Type type, in Inst inst, bool isSingle )
	{
		if ( !TypeTree.TryGet( type, out TypeTree.Node node ) )
			return;

		if ( inst.Op.IsShared )
			_blockedFloats = uint.MaxValue;

		Type definition = node.Definition;
		isSingle = IsSingle( node, inst, isSingle );
		if ( definition == typeof( CopyVector<,> ) )
		{
			_copies.Add( (inst.D, inst.N) );
			_copied |= 1u << inst.N & ~_changedFloats;
		}

		for ( int i = 0; i < node.Arguments.Length; i++ )
		{
			Type argument = node.Arguments[i];
			if ( !TryGetRegister( argument, inst, out int register ) )
			{
				Visit( argument, inst, isSingle );
				continue;
			}

			if ( register >= RegisterCount )
				continue;

			uint bit = 1u << register;
			Kind kind = inst.Op.IsShared ? Kind.Unknown : GetKind( node, i, isSingle );
			bool isChanged = IsTarget( argument, definition );
			if ( kind == Kind.Integer )
			{
				_usedIntegers |= bit;
				if ( isChanged )
					_changedIntegers |= bit;
			}
			else if ( kind == Kind.Float )
			{
				_usedFloats |= bit;
				if ( isChanged )
					_changedFloats |= bit;
			}
			else
			{
				_blockedIntegers |= bit;
				_blockedFloats |= bit;
			}
		}
	}

	public static bool TryGetRegister( Type type, in Inst inst, out int register )
	{
		register = type == typeof( RegD ) ? inst.D : type == typeof( RegN ) ? inst.N : type == typeof( RegM ) ? inst.M : type == typeof( RegA ) ? inst.A : -1;
		return register >= 0;
	}

	public static bool TryGetForm( Type definition, bool isSingle, Type[] arguments, out Type form )
	{
		form = null;
		if ( isSingle && _singleForms.TryGetValue( definition, out (Type Definition, int Lane) single ) )
			form = TypeTree.Make( single.Definition, arguments.Where( ( _, index ) => index != single.Lane ).ToArray() );
		return form != null;
	}

	public static bool IsSingle( in TypeTree.Node node, in Inst inst, bool isInherited )
	{
		Type definition = node.Definition;
		Type[] a = node.Arguments;
		if ( definition == typeof( LaneOf<> ) )
			return isInherited;
		if ( definition == typeof( CopyVector<,> ) )
			return true;
		if ( definition == typeof( ScalarFloat<,,,,> ) )
			return a[1] == typeof( LaneS );
		if ( definition == typeof( Each<,,,,,> ) )
			return a[1] == typeof( LaneS ) && a[2] == typeof( Scalar );
		if ( definition == typeof( FloatMulAdd4<,,,,,,> ) || definition == typeof( RegisterToFloat<,,,,,> ) )
			return a[2] == typeof( LaneS );
		if ( definition == typeof( FloatToRegister<,,,,,,> ) )
			return a[3] == typeof( LaneS );
		if ( definition == typeof( FloatTestFlags<,,> ) || definition == typeof( FloatTestIf<,,,,> ) || definition == typeof( FloatSelect<,,,,> ) )
			return a[0] == typeof( LaneS );
		if ( definition == typeof( LoadVector<,,> ) || definition == typeof( StoreVector<,,> )
			|| definition == typeof( LoadVectorPair<,,,> ) || definition == typeof( StoreVectorPair<,,,> ) )
			return a[0] == typeof( Access32 );
		if ( definition == typeof( MoveFromVector<,,,> ) || definition == typeof( MoveToVector<,,> ) )
			return a[0] == typeof( W );
		return definition == typeof( SetVector<,,> ) && a[0] == typeof( Shape64 ) && inst.Imm <= uint.MaxValue;
	}

	public static bool IsInteger( Type definition ) => _integerNodes.Contains( definition );

	public static bool IsTarget( Type argument, Type definition ) => argument == typeof( RegD ) && !_readingNodes.Contains( definition )
		|| argument == typeof( RegA ) && (definition == typeof( LoadPair<,,,,> ) || definition == typeof( LoadVectorPair<,,,> ))
		|| argument == typeof( RegN ) && (definition == typeof( BeforeIndex<,> ) || definition == typeof( AfterIndex<,> ));

	private static Kind GetKind( in TypeTree.Node node, int index, bool isSingle )
	{
		Type definition = node.Definition;
		if ( _integerNodes.Contains( definition ) )
			return Kind.Integer;
		if ( !isSingle )
			return Kind.Unknown;
		if ( definition == typeof( RegisterToFloat<,,,,,> ) || definition == typeof( MoveToVector<,,> ) )
			return node.Arguments[index] == typeof( RegN ) ? Kind.Integer : Kind.Float;
		if ( definition == typeof( FloatToRegister<,,,,,,> ) || definition == typeof( MoveFromVector<,,,> ) )
			return node.Arguments[index] == typeof( RegD ) ? Kind.Integer : Kind.Float;
		return Kind.Float;
	}

	public Type Hold( in TypeTree.Node node, int index, int register, bool isSingle )
	{
		if ( register >= RegisterCount )
			return null;

		return GetKind( node, index, isSingle ) switch
		{
			Kind.Integer => _integers[register],
			Kind.Float => _floats[register],
			_ => null,
		};
	}

	public (Type Enter, Type Leave) GetMoves()
	{
		List<Type> enter = new();
		List<Type> leave = new();
		for ( int register = 0; register < RegisterCount; register++ )
		{
			Type place = KeptRegisters.MakePlace( register );
			if ( (_usedIntegers >> register & 1) != 0 )
			{
				enter.Add( TypeTree.Make( typeof( CopyRegister<,> ), _integers[register], place ) );
				if ( (_changedIntegers >> register & 1) != 0 )
					leave.Add( TypeTree.Make( typeof( CopyRegister<,> ), place, _integers[register] ) );
			}

			if ( (_usedFloats >> register & 1) != 0 )
			{
				enter.Add( TypeTree.Make( typeof( CopySingle<,> ), _floats[register], place ) );
				if ( (_changedFloats >> register & 1) != 0 )
					leave.Add( TypeTree.Make( typeof( CopySingle<,> ), place, _floats[register] ) );
			}
		}

		return (TypeTree.Balance( TypeTree.Both, typeof( Nothing ), enter ), TypeTree.Balance( TypeTree.Both, typeof( Nothing ), leave ));
	}

	public Type GetCondition()
	{
		uint kept = (_copied | _changedFloats & ~FindReplaced()) & _usedFloats;
		List<Type> conditions = new();
		for ( int register = 0; register < RegisterCount; register++ )
		{
			if ( (kept >> register & 1) != 0 )
				conditions.Add( TypeTree.Make( typeof( IsSingleOnly<> ), KeptRegisters.MakePlace( register ) ) );
		}

		return TypeTree.Balance( TypeTree.AllOf, typeof( Always ), conditions );
	}

	private uint FindReplaced()
	{
		uint[] after = new uint[_blocks.Length];
		Array.Fill( after, uint.MaxValue );
		bool isChanged = true;
		while ( isChanged )
		{
			isChanged = false;
			for ( int i = 0; i < _blocks.Length; i++ )
			{
				uint before = i == 0 ? 0 : uint.MaxValue;
				for ( int other = 0; other < _blocks.Length; other++ )
				{
					if ( Follows( _blocks[other], _blocks[i] ) )
						before &= after[other];
				}

				uint value = before | _written[i];
				isChanged |= value != after[i];
				after[i] = value;
			}
		}

		uint replaced = uint.MaxValue;
		for ( int i = 0; i < _blocks.Length; i++ )
		{
			if ( Leaves( _blocks[i] ) )
				replaced &= after[i];
		}

		return replaced;
	}

	private bool Leaves( BasicBlock block ) => block.Flow switch
	{
		Flow.Jump => !Contains( block.Insts[^1].Imm ),
		Flow.Conditional => !Contains( block.Insts[^1].Imm ) || !Contains( block.End ),
		Flow.None or Flow.Call => !Contains( block.End ),
		_ => true,
	};

	private bool Contains( ulong address )
	{
		foreach ( BasicBlock block in _blocks )
		{
			if ( block.Start == address )
				return true;
		}

		return false;
	}
}
