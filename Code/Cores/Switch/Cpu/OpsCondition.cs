using System.Runtime.CompilerServices;
using static System.Runtime.CompilerServices.MethodImplOptions;

namespace Emulotl.Switch;

public interface ICondition
{
	static abstract bool Holds( ArmThread t, ulong[] x, ulong[] v, ref Frame i );
}

public interface IFlagCondition : ICondition
{
	static abstract bool OfDifference<S>( ulong a, ulong b ) where S : struct, ISize;
	static abstract bool OfResult<S>( ulong result ) where S : struct, ISize;
	static abstract bool OfFloats<L>( ulong a, ulong b ) where L : struct, ILane;
	static abstract bool OfFlags( uint flags );
}

public struct Equal : IFlagCondition
{
	[MethodImpl( AggressiveInlining )]
	public static bool Holds( ArmThread t, ulong[] x, ulong[] v, ref Frame i ) => t.Z;

	[MethodImpl( AggressiveInlining )]
	public static bool OfDifference<S>( ulong a, ulong b ) where S : struct, ISize => typeof( S ) == typeof( X ) ? a == b : (uint)a == (uint)b;

	[MethodImpl( AggressiveInlining )]
	public static bool OfResult<S>( ulong result ) where S : struct, ISize => typeof( S ) == typeof( X ) ? result == 0 : (uint)result == 0;

	[MethodImpl( AggressiveInlining )]
	public static bool OfFloats<L>( ulong a, ulong b ) where L : struct, ILane => Fp.Same<L>( a, b );

	[MethodImpl( AggressiveInlining )]
	public static bool OfFlags( uint flags ) => (flags & 4) != 0;
}

public struct CarrySet : IFlagCondition
{
	[MethodImpl( AggressiveInlining )]
	public static bool Holds( ArmThread t, ulong[] x, ulong[] v, ref Frame i ) => t.C;

	[MethodImpl( AggressiveInlining )]
	public static bool OfDifference<S>( ulong a, ulong b ) where S : struct, ISize => typeof( S ) == typeof( X ) ? a >= b : (uint)a >= (uint)b;

	[MethodImpl( AggressiveInlining )]
	public static bool OfResult<S>( ulong result ) where S : struct, ISize => false;

	[MethodImpl( AggressiveInlining )]
	public static bool OfFloats<L>( ulong a, ulong b ) where L : struct, ILane => !Fp.Less<L>( a, b );

	[MethodImpl( AggressiveInlining )]
	public static bool OfFlags( uint flags ) => (flags & 2) != 0;
}

public struct Negative : IFlagCondition
{
	[MethodImpl( AggressiveInlining )]
	public static bool Holds( ArmThread t, ulong[] x, ulong[] v, ref Frame i ) => t.N;

	[MethodImpl( AggressiveInlining )]
	public static bool OfDifference<S>( ulong a, ulong b ) where S : struct, ISize => typeof( S ) == typeof( X ) ? (long)(a - b) < 0 : (int)(a - b) < 0;

	[MethodImpl( AggressiveInlining )]
	public static bool OfResult<S>( ulong result ) where S : struct, ISize => typeof( S ) == typeof( X ) ? (long)result < 0 : (int)result < 0;

	[MethodImpl( AggressiveInlining )]
	public static bool OfFloats<L>( ulong a, ulong b ) where L : struct, ILane => Fp.Less<L>( a, b );

	[MethodImpl( AggressiveInlining )]
	public static bool OfFlags( uint flags ) => (flags & 8) != 0;
}

public struct Overflow : IFlagCondition
{
	[MethodImpl( AggressiveInlining )]
	public static bool Holds( ArmThread t, ulong[] x, ulong[] v, ref Frame i ) => t.O;

	[MethodImpl( AggressiveInlining )]
	public static bool OfDifference<S>( ulong a, ulong b ) where S : struct, ISize
		=> typeof( S ) == typeof( X ) ? (long)((a ^ b) & (a ^ (a - b))) < 0 : (int)((a ^ b) & (a ^ (a - b))) < 0;

	[MethodImpl( AggressiveInlining )]
	public static bool OfResult<S>( ulong result ) where S : struct, ISize => false;

	[MethodImpl( AggressiveInlining )]
	public static bool OfFloats<L>( ulong a, ulong b ) where L : struct, ILane => !(Fp.AtMost<L>( a, b ) || Fp.Less<L>( b, a ));

	[MethodImpl( AggressiveInlining )]
	public static bool OfFlags( uint flags ) => (flags & 1) != 0;
}

public struct UnsignedHigher : IFlagCondition
{
	[MethodImpl( AggressiveInlining )]
	public static bool Holds( ArmThread t, ulong[] x, ulong[] v, ref Frame i ) => t.C && !t.Z;

	[MethodImpl( AggressiveInlining )]
	public static bool OfDifference<S>( ulong a, ulong b ) where S : struct, ISize => typeof( S ) == typeof( X ) ? a > b : (uint)a > (uint)b;

	[MethodImpl( AggressiveInlining )]
	public static bool OfResult<S>( ulong result ) where S : struct, ISize => false;

	[MethodImpl( AggressiveInlining )]
	public static bool OfFloats<L>( ulong a, ulong b ) where L : struct, ILane => !Fp.AtMost<L>( a, b );

	[MethodImpl( AggressiveInlining )]
	public static bool OfFlags( uint flags ) => (flags & 6) == 2;
}

public struct SignedAtLeast : IFlagCondition
{
	[MethodImpl( AggressiveInlining )]
	public static bool Holds( ArmThread t, ulong[] x, ulong[] v, ref Frame i ) => t.N == t.O;

	[MethodImpl( AggressiveInlining )]
	public static bool OfDifference<S>( ulong a, ulong b ) where S : struct, ISize => typeof( S ) == typeof( X ) ? (long)a >= (long)b : (int)a >= (int)b;

	[MethodImpl( AggressiveInlining )]
	public static bool OfResult<S>( ulong result ) where S : struct, ISize => typeof( S ) == typeof( X ) ? (long)result >= 0 : (int)result >= 0;

	[MethodImpl( AggressiveInlining )]
	public static bool OfFloats<L>( ulong a, ulong b ) where L : struct, ILane => Fp.AtMost<L>( b, a );

	[MethodImpl( AggressiveInlining )]
	public static bool OfFlags( uint flags ) => (flags & 9) is 0 or 9;
}

public struct SignedGreater : IFlagCondition
{
	[MethodImpl( AggressiveInlining )]
	public static bool Holds( ArmThread t, ulong[] x, ulong[] v, ref Frame i ) => !t.Z && t.N == t.O;

	[MethodImpl( AggressiveInlining )]
	public static bool OfDifference<S>( ulong a, ulong b ) where S : struct, ISize => typeof( S ) == typeof( X ) ? (long)a > (long)b : (int)a > (int)b;

	[MethodImpl( AggressiveInlining )]
	public static bool OfResult<S>( ulong result ) where S : struct, ISize => typeof( S ) == typeof( X ) ? (long)result > 0 : (int)result > 0;

	[MethodImpl( AggressiveInlining )]
	public static bool OfFloats<L>( ulong a, ulong b ) where L : struct, ILane => Fp.Less<L>( b, a );

	[MethodImpl( AggressiveInlining )]
	public static bool OfFlags( uint flags ) => (flags & 13) is 0 or 9;
}

public struct Always : ICondition
{
	[MethodImpl( AggressiveInlining )]
	public static bool Holds( ArmThread t, ulong[] x, ulong[] v, ref Frame i ) => true;
}

public struct AllOf1<A, B> : ICondition where A : struct, ICondition where B : struct, ICondition
{
	[MethodImpl( AggressiveInlining )]
	public static bool Holds( ArmThread t, ulong[] x, ulong[] v, ref Frame i ) => A.Holds( t, x, v, ref i ) & B.Holds( t, x, v, ref i );
}

public struct AllOf2<A, B> : ICondition where A : struct, ICondition where B : struct, ICondition
{
	[MethodImpl( AggressiveInlining )]
	public static bool Holds( ArmThread t, ulong[] x, ulong[] v, ref Frame i ) => A.Holds( t, x, v, ref i ) & B.Holds( t, x, v, ref i );
}

public struct AllOf3<A, B> : ICondition where A : struct, ICondition where B : struct, ICondition
{
	[MethodImpl( AggressiveInlining )]
	public static bool Holds( ArmThread t, ulong[] x, ulong[] v, ref Frame i ) => A.Holds( t, x, v, ref i ) & B.Holds( t, x, v, ref i );
}

public struct AllOf4<A, B> : ICondition where A : struct, ICondition where B : struct, ICondition
{
	[MethodImpl( AggressiveInlining )]
	public static bool Holds( ArmThread t, ulong[] x, ulong[] v, ref Frame i ) => A.Holds( t, x, v, ref i ) & B.Holds( t, x, v, ref i );
}

public struct AllOf5<A, B> : ICondition where A : struct, ICondition where B : struct, ICondition
{
	[MethodImpl( AggressiveInlining )]
	public static bool Holds( ArmThread t, ulong[] x, ulong[] v, ref Frame i ) => A.Holds( t, x, v, ref i ) & B.Holds( t, x, v, ref i );
}

public struct IsSingleOnly<N> : ICondition where N : struct, IIndex
{
	[MethodImpl( AggressiveInlining )]
	public static bool Holds( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		int n = N.Of( ref i ) * 2;
		return (v[n] >> 32 | v[n + 1]) == 0;
	}
}

public struct Unless<T> : ICondition where T : struct, ICondition
{
	[MethodImpl( AggressiveInlining )]
	public static bool Holds( ArmThread t, ulong[] x, ulong[] v, ref Frame i ) => !T.Holds( t, x, v, ref i );
}

public struct RegisterZero<S, D> : ICondition where S : struct, ISize where D : struct, IIndex
{
	[MethodImpl( AggressiveInlining )]
	public static bool Holds( ArmThread t, ulong[] x, ulong[] v, ref Frame i ) => Reg.Trim<S>( D.Read( x, ref i ) ) == 0;
}

public struct BitClear<D, K> : ICondition where D : struct, IIndex where K : struct, INumber
{
	[MethodImpl( AggressiveInlining )]
	public static bool Holds( ArmThread t, ulong[] x, ulong[] v, ref Frame i ) => (D.Read( x, ref i ) & 1UL << (int)K.Of( ref i )) == 0;
}

public struct DifferenceTest<S, D, N, B, Q> : ICondition
	where S : struct, ISize where D : struct, IIndex where N : struct, IIndex where B : struct, IValue where Q : struct, IFlagCondition
{
	[MethodImpl( AggressiveInlining )]
	public static bool Holds( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		ulong a = N.Read( x, ref i );
		ulong b = B.Get( x, ref i );
		D.Write( x, ref i, Reg.Trim<S>( a - b ) );
		return Q.OfDifference<S>( a, b );
	}
}

public struct SumTest<S, D, N, B, Q> : ICondition
	where S : struct, ISize where D : struct, IIndex where N : struct, IIndex where B : struct, IValue where Q : struct, IFlagCondition
{
	[MethodImpl( AggressiveInlining )]
	public static bool Holds( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		ulong sum = N.Read( x, ref i ) + B.Get( x, ref i );
		D.Write( x, ref i, Reg.Trim<S>( sum ) );
		return Q.OfResult<S>( sum );
	}
}

public struct LogicTest<L, S, D, N, B, Q> : ICondition
	where L : struct, ILogic where S : struct, ISize where D : struct, IIndex where N : struct, IIndex where B : struct, IValue where Q : struct, IFlagCondition
{
	[MethodImpl( AggressiveInlining )]
	public static bool Holds( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		ulong result = L.Apply( N.Read( x, ref i ), B.Get( x, ref i ) );
		D.Write( x, ref i, Reg.Trim<S>( result ) );
		return Q.OfResult<S>( result );
	}
}

public struct FloatsTest<L, N, B, Q> : ICondition where L : struct, ILane where N : struct, IIndex where B : struct, ISource where Q : struct, IFlagCondition
{
	[MethodImpl( AggressiveInlining )]
	public static bool Holds( ArmThread t, ulong[] x, ulong[] v, ref Frame i ) => Q.OfFloats<L>( N.Bits<L>( v, ref i ), B.Lane<L>( v, 0, ref i ) );
}

public struct DifferenceTestIf<S, P, N, B, K, Q> : ICondition
	where S : struct, ISize where P : struct, ICondition where N : struct, IIndex where B : struct, IValue where K : struct, INumber
	where Q : struct, IFlagCondition
{
	[MethodImpl( AggressiveInlining )]
	public static bool Holds( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
		=> P.Holds( t, x, v, ref i ) ? Q.OfDifference<S>( N.Read( x, ref i ), B.Get( x, ref i ) ) : Q.OfFlags( (uint)K.Of( ref i ) );
}

public struct FloatsTestIf<L, P, N, M, K, Q> : ICondition
	where L : struct, ILane where P : struct, ICondition where N : struct, IIndex where M : struct, IIndex where K : struct, INumber
	where Q : struct, IFlagCondition
{
	[MethodImpl( AggressiveInlining )]
	public static bool Holds( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
		=> P.Holds( t, x, v, ref i ) ? Q.OfFloats<L>( N.Bits<L>( v, ref i ), M.Bits<L>( v, ref i ) ) : Q.OfFlags( (uint)K.Of( ref i ) );
}

public struct Decide<Q> : IOp where Q : struct, ICondition
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i ) => t.Decision = Q.Holds( t, x, v, ref i );
}

public struct Decided : ICondition
{
	[MethodImpl( AggressiveInlining )]
	public static bool Holds( ArmThread t, ulong[] x, ulong[] v, ref Frame i ) => t.Decision;
}
