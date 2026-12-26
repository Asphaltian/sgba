using System.Runtime.CompilerServices;
using static System.Runtime.CompilerServices.MethodImplOptions;

namespace Emulotl.Switch;

public interface ILane
{
	static abstract int Bits { get; }
	static abstract ulong Mask { get; }
}

public struct LaneB : ILane
{
	public static int Bits { [MethodImpl( AggressiveInlining )] get => 8; }
	public static ulong Mask { [MethodImpl( AggressiveInlining )] get => 0xFF; }
}

public struct LaneH : ILane
{
	public static int Bits { [MethodImpl( AggressiveInlining )] get => 16; }
	public static ulong Mask { [MethodImpl( AggressiveInlining )] get => 0xFFFF; }
}

public struct LaneS : ILane
{
	public static int Bits { [MethodImpl( AggressiveInlining )] get => 32; }
	public static ulong Mask { [MethodImpl( AggressiveInlining )] get => 0xFFFFFFFF; }
}

public struct LaneD : ILane
{
	public static int Bits { [MethodImpl( AggressiveInlining )] get => 64; }
	public static ulong Mask { [MethodImpl( AggressiveInlining )] get => ulong.MaxValue; }
}

public interface IShape
{
	static abstract bool Single { get; }
	static abstract bool Wide { get; }
}

public struct Scalar : IShape
{
	public static bool Single { [MethodImpl( AggressiveInlining )] get => true; }
	public static bool Wide { [MethodImpl( AggressiveInlining )] get => false; }
}

public struct Shape64 : IShape
{
	public static bool Single { [MethodImpl( AggressiveInlining )] get => false; }
	public static bool Wide { [MethodImpl( AggressiveInlining )] get => false; }
}

public struct Shape128 : IShape
{
	public static bool Single { [MethodImpl( AggressiveInlining )] get => false; }
	public static bool Wide { [MethodImpl( AggressiveInlining )] get => true; }
}

public static class Lane
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Get<L>( ulong[] v, int register, int index ) where L : struct, ILane
	{
		int bit = index * L.Bits;
		return v[register * 2 + (bit >> 6)] >> (bit & 63) & L.Mask;
	}

	[MethodImpl( AggressiveInlining )]
	public static void Set<L>( ulong[] v, int register, int index, ulong value ) where L : struct, ILane
	{
		int bit = index * L.Bits;
		int word = register * 2 + (bit >> 6);
		int shift = bit & 63;
		v[word] = v[word] & ~(L.Mask << shift) | (value & L.Mask) << shift;
	}

	[MethodImpl( AggressiveInlining )]
	public static long Signed<L>( ulong value ) where L : struct, ILane => (long)(value << (64 - L.Bits)) >> (64 - L.Bits);

	[MethodImpl( AggressiveInlining )]
	public static ulong Extend<G, L>( ulong value ) where G : struct, ISwitch where L : struct, ILane => typeof( G ) == typeof( Yes ) ? (ulong)Signed<L>( value ) : value & L.Mask;

	[MethodImpl( AggressiveInlining )]
	public static bool Less<G>( ulong a, ulong b ) where G : struct, ISwitch => typeof( G ) == typeof( Yes ) ? (long)a < (long)b : a < b;

	[MethodImpl( AggressiveInlining )]
	public static ulong Repeat<L>( ulong value ) where L : struct, ILane
	{
		value &= L.Mask;
		if ( L.Bits <= 8 ) value |= value << 8;
		if ( L.Bits <= 16 ) value |= value << 16;
		if ( L.Bits <= 32 ) value |= value << 32;
		return value;
	}

	public static ulong Saturate<G, L>( ArmThread t, Int128 value ) where G : struct, ISwitch where L : struct, ILane
	{
		Int128 high = typeof( G ) == typeof( Yes ) ? (Int128)(L.Mask >> 1) : (Int128)L.Mask;
		Int128 low = typeof( G ) == typeof( Yes ) ? -(Int128)(L.Mask >> 1) - 1 : 0;
		if ( value > high )
		{
			t.Fpsr |= Saturated;
			return (ulong)high;
		}

		if ( value < low )
		{
			t.Fpsr |= Saturated;
			return (ulong)low;
		}

		return (ulong)value;
	}

	public const uint Saturated = 1u << 27;
}

public interface ISource
{
	static abstract ulong Lane<L>( ulong[] v, int index, ref Frame i ) where L : struct, ILane;
	static abstract ulong Word<L>( ulong[] v, int index, ref Frame i ) where L : struct, ILane;
}

public struct LaneOf<M> : ISource where M : struct, IIndex
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Lane<L>( ulong[] v, int index, ref Frame i ) where L : struct, ILane => M.IsHeld ? M.Bits<L>( v, ref i ) : Switch.Lane.Get<L>( v, M.Of( ref i ), index );

	[MethodImpl( AggressiveInlining )]
	public static ulong Word<L>( ulong[] v, int index, ref Frame i ) where L : struct, ILane => v[M.Of( ref i ) * 2 + index];
}

public struct ElementOf<M, K> : ISource where M : struct, IIndex where K : struct, INumber
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Lane<L>( ulong[] v, int index, ref Frame i ) where L : struct, ILane => Switch.Lane.Get<L>( v, M.Of( ref i ), (int)K.Of( ref i ) );

	[MethodImpl( AggressiveInlining )]
	public static ulong Word<L>( ulong[] v, int index, ref Frame i ) where L : struct, ILane => Switch.Lane.Repeat<L>( Lane<L>( v, index, ref i ) );
}

public struct Immediate<K> : ISource where K : struct, INumber
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Lane<L>( ulong[] v, int index, ref Frame i ) where L : struct, ILane => K.Of( ref i );

	[MethodImpl( AggressiveInlining )]
	public static ulong Word<L>( ulong[] v, int index, ref Frame i ) where L : struct, ILane => K.Of( ref i );
}

public interface IElement
{
	static abstract ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane;

	static virtual bool IsWhole { [MethodImpl( AggressiveInlining )] get => false; }
	static virtual bool IsSensitive { [MethodImpl( AggressiveInlining )] get => false; }
	static virtual ulong ApplyWord<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane => throw new NotSupportedException();
}

public interface IWordElement : IElement
{
	static bool IElement.IsWhole { [MethodImpl( AggressiveInlining )] get => true; }
}

public interface IFloatElement : IElement
{
	static abstract ulong Compute<L>( ulong d, ulong a, ulong b ) where L : struct, ILane;
}

public struct Each<F, L, Q, D, N, B> : IOp
	where F : struct, IElement where L : struct, ILane where Q : struct, IShape where D : struct, IIndex where N : struct, IIndex where B : struct, ISource
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		if ( Q.Single )
		{
			D.SetBits( v, ref i, F.Apply<L>( t, D.Bits<L>( v, ref i ), N.Bits<L>( v, ref i ), B.Lane<L>( v, 0, ref i ) ) & L.Mask );
			return;
		}

		int d = D.Of( ref i ) * 2;
		ulong low = Word( t, v, 0, ref i );
		v[d + 1] = Q.Wide ? Word( t, v, 1, ref i ) : 0;
		v[d] = low;
	}

	[MethodImpl( AggressiveInlining )]
	private static ulong Word( ArmThread t, ulong[] v, int word, ref Frame i )
	{
		ulong old = v[D.Of( ref i ) * 2 + word];
		ulong a = v[N.Of( ref i ) * 2 + word];
		if ( F.IsWhole )
			return F.ApplyWord<L>( t, old, a, B.Word<L>( v, word, ref i ) );

		if ( typeof( L ) == typeof( LaneD ) )
			return F.Apply<L>( t, old, a, B.Lane<L>( v, word, ref i ) );

		if ( typeof( L ) == typeof( LaneS ) )
			return (uint)F.Apply<L>( t, (uint)old, (uint)a, B.Lane<L>( v, word * 2, ref i ) ) | F.Apply<L>( t, old >> 32, a >> 32, B.Lane<L>( v, word * 2 + 1, ref i ) ) << 32;

		int count = 64 / L.Bits;
		ulong result = 0;
		for ( int lane = 0; lane < count; lane++ )
		{
			int shift = lane * L.Bits;
			result |= (F.Apply<L>( t, old >> shift & L.Mask, a >> shift & L.Mask, B.Lane<L>( v, word * count + lane, ref i ) ) & L.Mask) << shift;
		}

		return result;
	}
}

public struct EachFloat<F, L, Q, D, N, B> : IOp
	where F : struct, IFloatElement where L : struct, ILane where Q : struct, IShape where D : struct, IIndex where N : struct, IIndex where B : struct, ISource
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		int d = D.Of( ref i ) * 2;
		int n = N.Of( ref i ) * 2;
		ulong high = 0;
		bool needsExact = Compute( v[d], v[n], B.Word<L>( v, 0, ref i ), out ulong low );
		if ( Q.Wide )
			needsExact |= Compute( v[d + 1], v[n + 1], B.Word<L>( v, 1, ref i ), out high );
		if ( needsExact )
		{
			Repair( t, v, d, n, B.Word<L>( v, 0, ref i ), B.Word<L>( v, 1, ref i ), Q.Wide );
			return;
		}

		v[d] = low;
		v[d + 1] = high;
	}

	[MethodImpl( AggressiveInlining )]
	private static bool Compute( ulong d, ulong a, ulong b, out ulong result )
	{
		if ( typeof( L ) == typeof( LaneD ) )
		{
			result = F.Compute<L>( d, a, b );
			return Fp.NeedsExact<F, L>( result, a, b );
		}

		ulong low = F.Compute<L>( (uint)d, (uint)a, (uint)b );
		ulong high = F.Compute<L>( d >> 32, a >> 32, b >> 32 );
		result = (uint)low | high << 32;
		return F.IsSensitive ? Fp.NeedsExact<F, L>( low, a, b ) || Fp.NeedsExact<F, L>( high, a >> 32, b >> 32 ) : float.IsNaN( Fp.F32( low ) + Fp.F32( high ) );
	}

	[MethodImpl( NoInlining )]
	private static void Repair( ArmThread t, ulong[] v, int d, int n, ulong low, ulong high, bool wide )
	{
		ulong result = Exact( t, v[d], v[n], low );
		v[d + 1] = wide ? Exact( t, v[d + 1], v[n + 1], high ) : 0;
		v[d] = result;
	}

	private static ulong Exact( ArmThread t, ulong d, ulong a, ulong b )
		=> typeof( L ) == typeof( LaneD ) ? F.Apply<L>( t, d, a, b ) : (uint)F.Apply<L>( t, (uint)d, (uint)a, (uint)b ) | F.Apply<L>( t, d >> 32, a >> 32, b >> 32 ) << 32;
}

public struct Pairwise<F, L, Q, D, N, M> : IOp
	where F : struct, IElement where L : struct, ILane where Q : struct, IShape where D : struct, IIndex where N : struct, IIndex where M : struct, IIndex
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		int d = D.Of( ref i ) * 2;
		int n = N.Of( ref i ) * 2;
		int m = M.Of( ref i ) * 2;
		if ( Q.Single )
		{
			ulong value = F.Apply<L>( t, 0, Lane.Get<L>( v, N.Of( ref i ), 0 ), Lane.Get<L>( v, N.Of( ref i ), 1 ) ) & L.Mask;
			v[d] = value;
			v[d + 1] = 0;
		}
		else if ( Q.Wide )
		{
			ulong low = typeof( L ) == typeof( LaneD ) ? F.Apply<L>( t, 0, v[n], v[n + 1] ) : Join( t, v[n], v[n + 1] );
			ulong high = typeof( L ) == typeof( LaneD ) ? F.Apply<L>( t, 0, v[m], v[m + 1] ) : Join( t, v[m], v[m + 1] );
			v[d] = low;
			v[d + 1] = high;
		}
		else
		{
			v[d] = Join( t, v[n], v[m] );
			v[d + 1] = 0;
		}
	}

	[MethodImpl( AggressiveInlining )]
	private static ulong Join( ArmThread t, ulong low, ulong high )
	{
		if ( F.IsWhole )
			return F.ApplyWord<L>( t, 0, Packed.Narrow<L>( low, high ), Packed.Narrow<L>( low >> L.Bits, high >> L.Bits ) );

		int half = 32 / L.Bits;
		ulong result = 0;
		for ( int lane = 0; lane < half; lane++ )
		{
			int shift = lane * L.Bits;
			int from = shift * 2;
			result |= (F.Apply<L>( t, 0, low >> from & L.Mask, low >> (from + L.Bits) & L.Mask ) & L.Mask) << shift;
			result |= (F.Apply<L>( t, 0, high >> from & L.Mask, high >> (from + L.Bits) & L.Mask ) & L.Mask) << (shift + 32);
		}

		return result;
	}
}

public struct PairwiseAdd<Q, D, N, M> : IOp where Q : struct, IShape where D : struct, IIndex where N : struct, IIndex where M : struct, IIndex
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		int n = N.Of( ref i ) * 2;
		int m = M.Of( ref i ) * 2;
		float first = Add( v[n] );
		float second = Add( v[Q.Wide ? n + 1 : m] );
		float third = Q.Wide ? Add( v[m] ) : 0;
		float fourth = Q.Wide ? Add( v[m + 1] ) : 0;
		if ( float.IsNaN( first + second + third + fourth ) )
		{
			Repair( t, v, D.Of( ref i ) | N.Of( ref i ) << 8 | M.Of( ref i ) << 16 );
			return;
		}

		v[D.Of( ref i ) * 2] = Fp.Bits( first ) | Fp.Bits( second ) << 32;
		v[D.Of( ref i ) * 2 + 1] = Q.Wide ? Fp.Bits( third ) | Fp.Bits( fourth ) << 32 : 0;
	}

	[MethodImpl( AggressiveInlining )]
	private static float Add( ulong pair ) => Fp.F32( pair ) + Fp.F32( pair >> 32 );

	[MethodImpl( NoInlining )]
	private static void Repair( ArmThread t, ulong[] v, int registers )
	{
		Frame frame = new() { D = (byte)registers, N = (byte)(registers >> 8), M = (byte)(registers >> 16) };
		Pairwise<FloatAdd, LaneS, Q, RegD, RegN, RegM>.Run( t, null, v, ref frame );
	}
}

public interface IWideElement
{
	static abstract ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane;
}

public struct LengthenLanes<F, G, L, U, Q, D, N, B> : IShared
	where F : struct, IWideElement where G : struct, ISwitch where L : struct, ILane where U : struct, ISwitch where Q : struct, IShape where D : struct, IIndex
	where N : struct, IIndex where B : struct, ISource
{
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		int d = D.Of( ref i );
		int wide = L.Bits * 2;
		int count = Q.Single ? 1 : 64 / L.Bits;
		int first = typeof( U ) == typeof( Yes ) ? count : 0;
		ulong mask = typeof( L ) == typeof( LaneS ) ? ulong.MaxValue : (1UL << wide) - 1;
		ulong low = 0;
		ulong high = 0;
		for ( int lane = 0; lane < count; lane++ )
		{
			int bit = lane * wide;
			int shift = bit & 63;
			ulong old = v[d * 2 + (bit >> 6)] >> shift & mask;
			ulong a = Lane.Extend<G, L>( Lane.Get<L>( v, N.Of( ref i ), first + lane ) );
			ulong b = Lane.Extend<G, L>( B.Lane<L>( v, first + lane, ref i ) );
			ulong value = (F.Apply<L>( t, old, a, b ) & mask) << shift;
			if ( bit < 64 ) low |= value;
			else high |= value;
		}

		v[d * 2] = low;
		v[d * 2 + 1] = high;
	}
}

public struct Lengthen<F, G, L, U, D, N, B> : IOp
	where F : struct, IWordElement where G : struct, ISwitch where L : struct, ILane where U : struct, ISwitch where D : struct, IIndex where N : struct, IIndex
	where B : struct, ISource
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		int d = D.Of( ref i ) * 2;
		int from = typeof( U ) == typeof( Yes ) ? 1 : 0;
		ulong a = v[N.Of( ref i ) * 2 + from];
		ulong b = B.Word<L>( v, from, ref i );
		ulong low = Word( t, v[d], a, b );
		v[d + 1] = Word( t, v[d + 1], a >> 32, b >> 32 );
		v[d] = low;
	}

	[MethodImpl( AggressiveInlining )]
	private static ulong Word( ArmThread t, ulong d, ulong a, ulong b )
	{
		a = Packed.Widen<G, L>( a );
		b = Packed.Widen<G, L>( b );
		if ( typeof( L ) == typeof( LaneB ) )
			return F.ApplyWord<LaneH>( t, d, a, b );
		return typeof( L ) == typeof( LaneH ) ? F.ApplyWord<LaneS>( t, d, a, b ) : F.ApplyWord<LaneD>( t, d, a, b );
	}
}

public struct LengthenShift<G, L, U, D, N, K> : IOp
	where G : struct, ISwitch where L : struct, ILane where U : struct, ISwitch where D : struct, IIndex where N : struct, IIndex where K : struct, INumber
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		ulong a = v[N.Of( ref i ) * 2 + (typeof( U ) == typeof( Yes ) ? 1 : 0)];
		int shift = (int)K.Of( ref i );
		Vector.Set( v, D.Of( ref i ), Word( a, shift ), Word( a >> 32, shift ) );
	}

	[MethodImpl( AggressiveInlining )]
	private static ulong Word( ulong a, int shift )
	{
		a = Packed.Widen<G, L>( a );
		if ( typeof( L ) == typeof( LaneB ) )
			return (a & Lane.Repeat<LaneH>( LaneH.Mask >> shift )) << shift;
		return typeof( L ) == typeof( LaneH ) ? (a & Lane.Repeat<LaneS>( LaneS.Mask >> shift )) << shift : a << shift;
	}
}

public struct Widen<F, G, L, U, D, N, M> : IOp
	where F : struct, IWordElement where G : struct, ISwitch where L : struct, ILane where U : struct, ISwitch where D : struct, IIndex where N : struct, IIndex
	where M : struct, IIndex
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		int n = N.Of( ref i ) * 2;
		ulong b = v[M.Of( ref i ) * 2 + (typeof( U ) == typeof( Yes ) ? 1 : 0)];
		Vector.Set( v, D.Of( ref i ), Word( t, v[n], b ), Word( t, v[n + 1], b >> 32 ) );
	}

	[MethodImpl( AggressiveInlining )]
	private static ulong Word( ArmThread t, ulong a, ulong b )
	{
		b = Packed.Widen<G, L>( b );
		if ( typeof( L ) == typeof( LaneB ) )
			return F.ApplyWord<LaneH>( t, 0, a, b );
		return typeof( L ) == typeof( LaneH ) ? F.ApplyWord<LaneS>( t, 0, a, b ) : F.ApplyWord<LaneD>( t, 0, a, b );
	}
}

public struct NarrowHigh<F, R, L, U, D, N, M> : IOp
	where F : struct, IWordElement where R : struct, ISwitch where L : struct, ILane where U : struct, ISwitch where D : struct, IIndex where N : struct, IIndex
	where M : struct, IIndex
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		int n = N.Of( ref i ) * 2;
		int m = M.Of( ref i ) * 2;
		Vector.SetPart<U>( v, D.Of( ref i ), Packed.Narrow<L>( Word( t, v[n], v[m] ), Word( t, v[n + 1], v[m + 1] ) ) );
	}

	[MethodImpl( AggressiveInlining )]
	private static ulong Word( ArmThread t, ulong a, ulong b )
	{
		if ( typeof( L ) == typeof( LaneB ) )
			return Word<LaneH>( t, a, b );
		return typeof( L ) == typeof( LaneH ) ? Word<LaneS>( t, a, b ) : Word<LaneD>( t, a, b );
	}

	[MethodImpl( AggressiveInlining )]
	private static ulong Word<W>( ArmThread t, ulong a, ulong b ) where W : struct, ILane
	{
		ulong sum = F.ApplyWord<W>( t, 0, a, b );
		if ( typeof( R ) == typeof( Yes ) )
			sum = Packed.Add<W>( sum, Lane.Repeat<W>( 1UL << (L.Bits - 1) ) );
		return sum >> L.Bits;
	}
}

public static class Vector
{
	[MethodImpl( AggressiveInlining )]
	public static void SetPart<U>( ulong[] v, int register, ulong value ) where U : struct, ISwitch
	{
		if ( typeof( U ) == typeof( Yes ) )
		{
			v[register * 2 + 1] = value;
		}
		else
		{
			v[register * 2] = value;
			v[register * 2 + 1] = 0;
		}
	}

	[MethodImpl( AggressiveInlining )]
	public static void Set( ulong[] v, int register, ulong low, ulong high )
	{
		v[register * 2] = low;
		v[register * 2 + 1] = high;
	}
}

public struct NarrowShift<G, T, R, C, L, U, Q, D, N, K> : IOp
	where G : struct, ISwitch where T : struct, ISwitch where R : struct, ISwitch where C : struct, ISwitch where L : struct, ILane where U : struct, ISwitch
	where Q : struct, IShape where D : struct, IIndex where N : struct, IIndex where K : struct, INumber
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		int n = N.Of( ref i ) * 2;
		int shift = (int)K.Of( ref i );
		ulong result = Q.Single
			? Packed.Narrow<L>( Word( t, v[n] & (typeof( L ) == typeof( LaneS ) ? ulong.MaxValue : (1UL << L.Bits * 2) - 1), shift ) )
			: Packed.Narrow<L>( Word( t, v[n], shift ), Word( t, v[n + 1], shift ) );
		Vector.SetPart<U>( v, D.Of( ref i ), result );
	}

	[MethodImpl( AggressiveInlining )]
	private static ulong Word( ArmThread t, ulong a, int shift )
	{
		if ( typeof( L ) == typeof( LaneB ) )
			return Word<LaneH>( t, a, shift );
		return typeof( L ) == typeof( LaneH ) ? Word<LaneS>( t, a, shift ) : Word<LaneD>( t, a, shift );
	}

	[MethodImpl( AggressiveInlining )]
	private static ulong Word<W>( ArmThread t, ulong a, int shift ) where W : struct, ILane
	{
		if ( shift > 0 )
			a = Packed.ShiftRight<G, R, W>( a, shift );
		return typeof( C ) == typeof( Yes ) ? Packed.Clamp<G, T, L, W>( t, a ) : a;
	}
}

public struct Across<F, L, Q, D, N> : IShared where F : struct, IElement where L : struct, ILane where Q : struct, IShape where D : struct, IIndex where N : struct, IIndex
{
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		int count = (Q.Wide ? 128 : 64) / L.Bits;
		ulong result = Lane.Get<L>( v, N.Of( ref i ), 0 );
		for ( int lane = 1; lane < count; lane++ )
			result = F.Apply<L>( t, 0, result, Lane.Get<L>( v, N.Of( ref i ), lane ) ) & L.Mask;
		Vector.Set( v, D.Of( ref i ), result, 0 );
	}
}

public struct AcrossPairs<F, L, D, N> : IShared where F : struct, IElement where L : struct, ILane where D : struct, IIndex where N : struct, IIndex
{
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		int n = N.Of( ref i );
		ulong low = F.Apply<L>( t, 0, Lane.Get<L>( v, n, 0 ), Lane.Get<L>( v, n, 1 ) ) & L.Mask;
		ulong high = F.Apply<L>( t, 0, Lane.Get<L>( v, n, 2 ), Lane.Get<L>( v, n, 3 ) ) & L.Mask;
		Vector.Set( v, D.Of( ref i ), F.Apply<L>( t, 0, low, high ) & L.Mask, 0 );
	}
}

public struct AcrossLong<G, L, Q, D, N> : IShared where G : struct, ISwitch where L : struct, ILane where Q : struct, IShape where D : struct, IIndex where N : struct, IIndex
{
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		int count = (Q.Wide ? 128 : 64) / L.Bits;
		ulong result = 0;
		for ( int lane = 0; lane < count; lane++ )
			result += Lane.Extend<G, L>( Lane.Get<L>( v, N.Of( ref i ), lane ) );
		Vector.Set( v, D.Of( ref i ), typeof( L ) == typeof( LaneS ) ? result : result & ((1UL << (L.Bits * 2)) - 1), 0 );
	}
}

public struct PairLong<G, P, L, Q, D, N> : IOp
	where G : struct, ISwitch where P : struct, ISwitch where L : struct, ILane where Q : struct, IShape where D : struct, IIndex where N : struct, IIndex
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		int d = D.Of( ref i ) * 2;
		int n = N.Of( ref i ) * 2;
		ulong low = Word( v[d], v[n] );
		v[d + 1] = Q.Wide ? Word( v[d + 1], v[n + 1] ) : 0;
		v[d] = low;
	}

	[MethodImpl( AggressiveInlining )]
	private static ulong Word( ulong old, ulong value )
	{
		if ( typeof( L ) == typeof( LaneB ) )
			return Word<LaneH>( old, value );
		return typeof( L ) == typeof( LaneH ) ? Word<LaneS>( old, value ) : Word<LaneD>( old, value );
	}

	[MethodImpl( AggressiveInlining )]
	private static ulong Word<W>( ulong old, ulong value ) where W : struct, ILane
	{
		ulong sum = Packed.Add<W>( Packed.Extend<G, L>( value ), Packed.Extend<G, L>( value >> L.Bits ) );
		return typeof( P ) == typeof( Yes ) ? Packed.Add<W>( old, sum ) : sum;
	}
}

public enum PermuteKind
{
	Zip1,
	Zip2,
	Uzp1,
	Uzp2,
	Trn1,
	Trn2,
}

public struct Permute<P, L, Q, D, N, M> : IOp
	where P : struct, IConst where L : struct, ILane where Q : struct, IShape where D : struct, IIndex where N : struct, IIndex where M : struct, IIndex
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		int n = N.Of( ref i ) * 2;
		int m = M.Of( ref i ) * 2;
		ulong low;
		ulong high = 0;
		if ( typeof( L ) == typeof( LaneD ) )
		{
			int part = P.Value is (ulong)PermuteKind.Zip1 or (ulong)PermuteKind.Uzp1 or (ulong)PermuteKind.Trn1 ? 0 : 1;
			low = v[n + part];
			high = v[m + part];
		}
		else if ( P.Value is (ulong)PermuteKind.Zip1 or (ulong)PermuteKind.Zip2 )
		{
			int part = Q.Wide && P.Value == (ulong)PermuteKind.Zip2 ? 1 : 0;
			ulong a = v[n + part];
			ulong b = v[m + part];
			low = !Q.Wide && P.Value == (ulong)PermuteKind.Zip2 ? Interleave( a >> 32, b >> 32 ) : Interleave( a, b );
			if ( Q.Wide )
				high = Interleave( a >> 32, b >> 32 );
		}
		else if ( P.Value is (ulong)PermuteKind.Uzp1 or (ulong)PermuteKind.Uzp2 )
		{
			int shift = P.Value == (ulong)PermuteKind.Uzp2 ? L.Bits : 0;
			low = Packed.Narrow<L>( v[n] >> shift, v[Q.Wide ? n + 1 : m] >> shift );
			if ( Q.Wide )
				high = Packed.Narrow<L>( v[m] >> shift, v[m + 1] >> shift );
		}
		else
		{
			int shift = P.Value == (ulong)PermuteKind.Trn2 ? L.Bits : 0;
			low = Transpose( v[n] >> shift, v[m] >> shift );
			if ( Q.Wide )
				high = Transpose( v[n + 1] >> shift, v[m + 1] >> shift );
		}

		Vector.Set( v, D.Of( ref i ), low, high );
	}

	[MethodImpl( AggressiveInlining )]
	private static ulong Interleave( ulong a, ulong b ) => Packed.Widen<No, L>( a ) | Packed.Widen<No, L>( b ) << L.Bits;

	[MethodImpl( AggressiveInlining )]
	private static ulong Transpose( ulong a, ulong b ) => Packed.Extend<No, L>( a ) | Packed.Extend<No, L>( b ) << L.Bits;
}

public struct ExtractVector<Q, D, N, M, K> : IOp where Q : struct, IShape where D : struct, IIndex where N : struct, IIndex where M : struct, IIndex where K : struct, INumber
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		int n = N.Of( ref i ) * 2;
		int m = M.Of( ref i ) * 2;
		int start = (int)K.Of( ref i );
		int shift = (start & 7) * 8;
		if ( !Q.Wide )
		{
			Vector.Set( v, D.Of( ref i ), Pick( v[n], v[m], shift ), 0 );
			return;
		}

		ulong low = start < 8 ? Pick( v[n], v[n + 1], shift ) : Pick( v[n + 1], v[m], shift );
		ulong high = start < 8 ? Pick( v[n + 1], v[m], shift ) : Pick( v[m], v[m + 1], shift );
		Vector.Set( v, D.Of( ref i ), low, high );
	}

	[MethodImpl( AggressiveInlining )]
	private static ulong Pick( ulong low, ulong high, int shift ) => shift == 0 ? low : low >> shift | high << (64 - shift);
}

public struct TableLookup<T, Q, C, D, N, M> : IShared
	where T : struct, ISwitch where Q : struct, IShape where C : struct, IConst where D : struct, IIndex where N : struct, IIndex where M : struct, IIndex
{
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		int limit = (int)C.Value * 16;
		int d = D.Of( ref i );
		ulong low = 0;
		ulong high = 0;
		for ( int lane = 0; lane < (Q.Wide ? 16 : 8); lane++ )
		{
			int index = (int)Lane.Get<LaneB>( v, M.Of( ref i ), lane );
			ulong value = 0;
			if ( index < limit )
				value = Lane.Get<LaneB>( v, (N.Of( ref i ) + (index >> 4)) & 31, index & 15 );
			else if ( typeof( T ) == typeof( Yes ) )
				value = Lane.Get<LaneB>( v, d, lane );
			if ( lane < 8 ) low |= value << (lane * 8);
			else high |= value << ((lane - 8) * 8);
		}

		Vector.Set( v, d, low, high );
	}
}

public struct Duplicate<L, Q, D, B> : IOp where L : struct, ILane where Q : struct, IShape where D : struct, IIndex where B : struct, ISource
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		ulong value = Q.Single ? B.Lane<L>( v, 0, ref i ) : Lane.Repeat<L>( B.Lane<L>( v, 0, ref i ) );
		Vector.Set( v, D.Of( ref i ), value, Q.Wide ? value : 0 );
	}
}

public struct DuplicateRegister<L, Q, D, N> : IOp where L : struct, ILane where Q : struct, IShape where D : struct, IIndex where N : struct, IIndex
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		ulong value = Lane.Repeat<L>( N.Read( x, ref i ) );
		Vector.Set( v, D.Of( ref i ), value, Q.Wide ? value : 0 );
	}
}

public struct InsertRegister<L, D, N, K> : IOp where L : struct, ILane where D : struct, IIndex where N : struct, IIndex where K : struct, INumber
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i ) => Lane.Set<L>( v, D.Of( ref i ), (int)K.Of( ref i ), N.Read( x, ref i ) );
}

public struct InsertElement<L, D, N, K, J> : IOp where L : struct, ILane where D : struct, IIndex where N : struct, IIndex where K : struct, INumber where J : struct, INumber
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
		=> Lane.Set<L>( v, D.Of( ref i ), (int)K.Of( ref i ), Lane.Get<L>( v, N.Of( ref i ), (int)J.Of( ref i ) ) );
}

public struct MoveToRegister<G, S, L, D, N, K> : IOp
	where G : struct, ISwitch where S : struct, ISize where L : struct, ILane where D : struct, IIndex where N : struct, IIndex where K : struct, INumber
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
		=> D.Write( x, ref i, Reg.Trim<S>( Lane.Extend<G, L>( Lane.Get<L>( v, N.Of( ref i ), (int)K.Of( ref i ) ) ) ) );
}

public struct CopyVector<D, N> : IOp where D : struct, IIndex where N : struct, IIndex
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		if ( D.IsHeld || N.IsHeld )
			D.SetSingle( v, ref i, N.Single( v, ref i ) );
		else
			Vector.Set( v, D.Of( ref i ), v[N.Of( ref i ) * 2], v[N.Of( ref i ) * 2 + 1] );
	}
}

public struct SetVector<Q, D, K> : IOp where Q : struct, IShape where D : struct, IIndex where K : struct, INumber
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i ) 
	{
		if ( Q.Wide )
			Vector.Set( v, D.Of( ref i ), K.Of( ref i ), K.Of( ref i ) );
		else
			D.SetBits( v, ref i, K.Of( ref i ) );
	}
}

public struct LoadStructures<L, Q, G, R, C, D, P> : IShared
	where L : struct, ILane where Q : struct, IShape where G : struct, ISwitch where R : struct, IConst where C : struct, IConst where D : struct, IIndex
	where P : struct, IAddress
{
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		ulong address = P.Get( x, ref i );
		int lanes = (Q.Wide ? 128 : 64) / L.Bits;
		int repeats = (int)R.Value;
		int structure = (int)C.Value;
		int d = D.Of( ref i );
		ulong at = address;
		if ( structure == 1 )
		{
			int size = Q.Wide ? 16 : 8;
			for ( int repeat = 0; repeat < repeats; repeat++ )
				Whole( t.Memory, v, (d + repeat) & 31, address + (ulong)(repeat * size) );
			return;
		}

		for ( int repeat = 0; repeat < repeats; repeat++ )
		{
			for ( int lane = 0; lane < lanes; lane++ )
			{
				for ( int part = 0; part < structure; part++ )
				{
					int register = (d + repeat + part) & 31;
					if ( typeof( G ) == typeof( Yes ) )
					{
						Lane.Set<L>( v, register, lane, Structure.Read<L>( t.Memory, at ) );
						if ( !Q.Wide && lane == lanes - 1 )
							v[register * 2 + 1] = 0;
					}
					else
					{
						Structure.Write<L>( t.Memory, at, Lane.Get<L>( v, register, lane ) );
					}
					at += (ulong)(L.Bits / 8);
				}
			}
		}

	}

	[MethodImpl( AggressiveInlining )]
	private static void Whole( GuestMemory memory, ulong[] v, int register, ulong address )
	{
		if ( typeof( G ) == typeof( Yes ) )
		{
			Vector.Set( v, register, memory.Read64( address ), Q.Wide ? memory.Read64( address + 8 ) : 0 );
			return;
		}

		memory.Write64( address, v[register * 2] );
		if ( Q.Wide )
			memory.Write64( address + 8, v[register * 2 + 1] );
	}
}

public struct LoadOneLane<L, G, D, K, P> : IOp where L : struct, ILane where G : struct, ISwitch where D : struct, IIndex where K : struct, INumber where P : struct, IAddress
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		ulong address = P.Get( x, ref i );
		if ( typeof( G ) == typeof( Yes ) )
			Lane.Set<L>( v, D.Of( ref i ), (int)K.Of( ref i ), Structure.Read<L>( t.Memory, address ) );
		else
			Structure.Write<L>( t.Memory, address, Lane.Get<L>( v, D.Of( ref i ), (int)K.Of( ref i ) ) );
	}
}

public struct LoadLane<L, G, C, D, K, P> : IShared
	where L : struct, ILane where G : struct, ISwitch where C : struct, IConst where D : struct, IIndex where K : struct, INumber where P : struct, IAddress
{
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		ulong address = P.Get( x, ref i );
		int lane = (int)K.Of( ref i );
		for ( int part = 0; part < (int)C.Value; part++ )
		{
			int register = (D.Of( ref i ) + part) & 31;
			ulong at = address + (ulong)(part * L.Bits / 8);
			if ( typeof( G ) == typeof( Yes ) )
				Lane.Set<L>( v, register, lane, Structure.Read<L>( t.Memory, at ) );
			else
				Structure.Write<L>( t.Memory, at, Lane.Get<L>( v, register, lane ) );
		}

	}
}

public struct LoadRepeat<L, Q, C, D, P> : IShared where L : struct, ILane where Q : struct, IShape where C : struct, IConst where D : struct, IIndex where P : struct, IAddress
{
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		ulong address = P.Get( x, ref i );
		for ( int part = 0; part < (int)C.Value; part++ )
		{
			ulong value = Lane.Repeat<L>( Structure.Read<L>( t.Memory, address + (ulong)(part * L.Bits / 8) ) );
			Vector.Set( v, (D.Of( ref i ) + part) & 31, value, Q.Wide ? value : 0 );
		}

	}
}

public static class Structure
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Read<L>( GuestMemory memory, ulong address ) where L : struct, ILane
		=> L.Bits switch { 8 => memory.Read8( address ), 16 => memory.Read16( address ), 32 => memory.Read32( address ), _ => memory.Read64( address ) };

	[MethodImpl( AggressiveInlining )]
	public static void Write<L>( GuestMemory memory, ulong address, ulong value ) where L : struct, ILane
	{
		if ( typeof( L ) == typeof( LaneB ) ) memory.Write8( address, (byte)value );
		else if ( typeof( L ) == typeof( LaneH ) ) memory.Write16( address, (ushort)value );
		else if ( typeof( L ) == typeof( LaneS ) ) memory.Write32( address, (uint)value );
		else memory.Write64( address, value );
	}
}
