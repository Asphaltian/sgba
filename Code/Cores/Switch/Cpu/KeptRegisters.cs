using System.Collections.Concurrent;

namespace Emulotl.Switch;

public struct Source<K> : IIndex where K : struct { }
public struct Target<K> : IIndex where K : struct { }

public static class KeptRegisters
{
	private const ulong All = ulong.MaxValue;
	private const int FloatStart = 32;

	private static readonly Type[] _integerSlots =
	[
		typeof( HolderX0<> ), typeof( HolderX1<> ), typeof( HolderX2<> ), typeof( HolderX3<> ),
		typeof( HolderX4<> ), typeof( HolderX5<> ), typeof( HolderX6<> ), typeof( HolderX7<> ),
		typeof( HolderX8<> ), typeof( HolderX9<> ), typeof( HolderX10<> ), typeof( HolderX11<> ),
		typeof( HolderX12<> ), typeof( HolderX13<> ), typeof( HolderX14<> ), typeof( HolderX15<> ),
		typeof( HolderX16<> ), typeof( HolderX17<> ), typeof( HolderX18<> ), typeof( HolderX19<> ),
		typeof( HolderX20<> ), typeof( HolderX21<> ), typeof( HolderX22<> ), typeof( HolderX23<> ),
		typeof( HolderX24<> ), typeof( HolderX25<> ), typeof( HolderX26<> ), typeof( HolderX27<> ),
		typeof( HolderX28<> ), typeof( HolderX29<> ), typeof( HolderX30<> ), typeof( HolderX31<> ),
	];

	private static readonly Type[] _floatSlots =
	[
		typeof( HolderS0<> ), typeof( HolderS1<> ), typeof( HolderS2<> ), typeof( HolderS3<> ),
		typeof( HolderS4<> ), typeof( HolderS5<> ), typeof( HolderS6<> ), typeof( HolderS7<> ),
		typeof( HolderS8<> ), typeof( HolderS9<> ), typeof( HolderS10<> ), typeof( HolderS11<> ),
		typeof( HolderS12<> ), typeof( HolderS13<> ), typeof( HolderS14<> ), typeof( HolderS15<> ),
		typeof( HolderS16<> ), typeof( HolderS17<> ), typeof( HolderS18<> ), typeof( HolderS19<> ),
		typeof( HolderS20<> ), typeof( HolderS21<> ), typeof( HolderS22<> ), typeof( HolderS23<> ),
		typeof( HolderS24<> ), typeof( HolderS25<> ), typeof( HolderS26<> ), typeof( HolderS27<> ),
		typeof( HolderS28<> ), typeof( HolderS29<> ), typeof( HolderS30<> ), typeof( HolderS31<> ),
	];

	[SkipHotload]
	private static readonly HashSet<Type> _fusedNodes =
	[
		typeof( Decide<> ), typeof( DifferenceTest<,,,,> ), typeof( SumTest<,,,,> ), typeof( LogicTest<,,,,,> ), typeof( DifferenceTestIf<,,,,,> ),
		typeof( JumpRegister<> ), typeof( CallRegister<,> ),
	];

	[SkipHotload]
	private static readonly HashSet<Type> _uncertainNodes =
	[
		typeof( CompareIf<,,,,,> ), typeof( DifferenceTestIf<,,,,,> ), typeof( FloatTestIf<,,,,> ), typeof( FloatsTestIf<,,,,,> ), typeof( FloatSelect<,,,,> ),
	];

	[SkipHotload]
	private static readonly HashSet<Type> _toVectorNodes = [typeof( RegisterToFloat<,,,,,> ), typeof( MoveToVector<,,> )];

	[SkipHotload]
	private static readonly HashSet<Type> _fromVectorNodes = [typeof( FloatToRegister<,,,,,,> ), typeof( MoveFromVector<,,,> )];

	[SkipHotload]
	private static readonly HashSet<Type> _vectorNodes =
	[
		typeof( LoadVector<,,> ), typeof( StoreVector<,,> ), typeof( LoadVectorPair<,,,> ), typeof( StoreVectorPair<,,,> ), typeof( CopyVector<,> ),
		typeof( ScalarFloat<,,,,> ), typeof( FloatMulAdd4<,,,,,,> ), typeof( Each<,,,,,> ), typeof( FloatTestFlags<,,> ), typeof( FloatsTest<,,,> ),
		typeof( FloatTestIf<,,,,> ), typeof( FloatsTestIf<,,,,,> ), typeof( FloatSelect<,,,,> ), typeof( SetVector<,,> ),
	];

	[SkipHotload]
	private static readonly HashSet<Type> _mergingNodes =
	[
		typeof( MoveKeep<,,,> ), typeof( BitfieldInsert<,,,,> ), typeof( Each<,,,,,> ), typeof( BeforeIndex<,> ), typeof( AfterIndex<,> ),
	];

	public record struct Access( ulong Read, ulong Set, ulong Lost, ulong Touched );

	private enum Kind
	{
		Unknown,
		Integer,
		Vector,
		Float,
	}

	[SkipHotload]
	private static ConcurrentDictionary<Type, Mark> _marks = new();

	private readonly record struct Mark( int Register, bool IsTarget );

	private ref struct Scan
	{
		public ulong Known;
		public ulong Unsaved;
		public Access Access;
		public bool IsHot;
		public bool IsMeasuring;
	}

	public static Type MakeMark( int register, bool isTarget )
	{
		Type type = MakeIndex( isTarget ? typeof( Target<> ) : typeof( Source<> ), register );
		_marks.TryAdd( type, new Mark( register, isTarget ) );
		return type;
	}

	private static Type MakeIndex( Type definition, int register ) => TypeTree.Make( definition, Sizes.Get( register + 1 ) );

	public static Type MakePlace( int register ) => MakeIndex( typeof( Register<> ), register );

	public static Access Measure( Type type, in Inst inst, bool isHot )
	{
		if ( inst.Op.IsShared )
			return new Access( All, 0, All, All );

		Scan scan = new() { IsHot = isHot, IsMeasuring = true };
		Visit( type, inst, true, false, ref scan );
		Access access = scan.Access;
		ulong lost = inst.Flow == Flow.Call ? Bit( ArmThread.LR, false ) : 0;
		if ( TypeTree.TryGet( type, out TypeTree.Node root ) && GetKind( root, true, false ) == Kind.Unknown )
			lost |= Both( inst.D ) | Both( inst.N ) | Both( inst.M ) | Both( inst.A );
		lost |= access.Lost;
		return access with { Set = access.Set & ~lost, Lost = lost, Touched = access.Touched | lost };
	}

	public static Type Apply( Type type, in Inst inst, bool isHot, ulong unsaved, ref ulong known )
	{
		Access access = Measure( type, inst, isHot );
		if ( !inst.Op.IsShared )
		{
			Scan scan = new() { Known = known, Unsaved = unsaved, IsHot = isHot };
			type = Visit( type, inst, true, false, ref scan );
			known |= scan.Access.Read;
		}

		known = (known | access.Set) & ~access.Lost;
		return type;
	}

	private static ulong Bit( int register, bool isFloat ) => register < FloatStart ? 1UL << (isFloat ? FloatStart + register : register) : 0;

	private static ulong Both( int register ) => Bit( register, false ) | Bit( register, true );

	private static Kind GetKind( in TypeTree.Node node, bool isTarget, bool isSingle )
	{
		Type definition = node.Definition;
		if ( HeldLoop.IsInteger( definition ) || _fusedNodes.Contains( definition ) )
			return Kind.Integer;
		if ( isTarget ? _fromVectorNodes.Contains( definition ) : _toVectorNodes.Contains( definition ) )
			return Kind.Integer;
		if ( isSingle && definition != typeof( CopyVector<,> ) )
			return Kind.Float;
		return _vectorNodes.Contains( definition ) || _toVectorNodes.Contains( definition ) || _fromVectorNodes.Contains( definition ) ? Kind.Vector : Kind.Unknown;
	}

	private static bool IsSingle( in TypeTree.Node node, in Inst inst, bool isInherited )
	{
		if ( node.Definition == typeof( FloatsTest<,,,> ) || node.Definition == typeof( FloatsTestIf<,,,,,> ) )
			return node.Arguments[0] == typeof( LaneS );
		return HeldLoop.IsSingle( node, inst, isInherited );
	}

	private static Type Visit( Type type, in Inst inst, bool isCertain, bool isSingle, ref Scan scan )
	{
		if ( !TypeTree.TryGet( type, out TypeTree.Node node ) )
			return type;

		Type definition = node.Definition;
		Type[] arguments = new Type[node.Arguments.Length];
		isSingle = scan.IsHot && IsSingle( node, inst, isSingle );
		bool isPair = !scan.IsHot && (definition == typeof( LoadPair<,,,,> ) || definition == typeof( StorePair<,,,> ));
		bool isWhole = isCertain && !_uncertainNodes.Contains( definition );
		bool isMerging = _mergingNodes.Contains( definition );
		bool isChanged = false;
		for ( int i = 0; i < arguments.Length; i++ )
		{
			Type argument = node.Arguments[i];
			if ( _marks.TryGetValue( argument, out Mark mark ) )
				arguments[i] = Place( argument, mark, isPair ? Kind.Unknown : GetKind( node, mark.IsTarget, isSingle ), isWhole, isMerging, ref scan );
			else
				arguments[i] = Visit( argument, inst, isWhole, isSingle, ref scan );
			isChanged |= arguments[i] != argument;
		}

		if ( scan.IsMeasuring )
			return type;
		if ( scan.IsHot && definition != typeof( CopyVector<,> ) && HeldLoop.TryGetForm( definition, isSingle, arguments, out Type form ) )
			return form;
		if ( isPair && inst.D != ArmThread.ZR && inst.A != ArmThread.ZR && node.Arguments[1] != typeof( Sxtw ) )
			return ShortForms.MakePlaces( definition, arguments );
		return isChanged || ShortForms.Exists( definition ) ? ShortForms.Make( definition, arguments ) : type;
	}

	private static Type Place( Type type, Mark mark, Kind kind, bool isCertain, bool isMerging, ref Scan scan )
	{
		(int register, bool isTarget) = mark;
		bool isKept = kind is Kind.Integer or Kind.Float && register < FloatStart;
		ulong bit = kind == Kind.Unknown ? Both( register ) : Bit( register, kind != Kind.Integer );
		bool isKnown = (scan.Known & bit) != 0;
		if ( scan.IsMeasuring )
		{
			if ( !isKept )
				scan.Access.Touched |= bit;
			if ( !isKept && isTarget )
				scan.Access.Lost |= bit;
			if ( isKept && isTarget )
				scan.Access.Set |= bit;
			if ( isKept && (!isTarget || isMerging) )
				scan.Access.Read |= bit;
			return type;
		}

		if ( !isKept || !isKnown && !isTarget && !isCertain )
			return MakePlace( register );
		if ( !isTarget )
			scan.Access.Read |= bit;

		bool isUnsaved = isTarget && (scan.Unsaved & bit) != 0 && (isKnown || !isMerging);
		Type state = isUnsaved ? typeof( Held ) : isKnown ? typeof( Known ) : isTarget ? typeof( Written ) : typeof( Fetched );
		return TypeTree.Make( (kind == Kind.Float ? _floatSlots : _integerSlots)[register], state );
	}
}
