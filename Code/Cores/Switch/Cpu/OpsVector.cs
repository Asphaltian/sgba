using System.Numerics;
using System.Runtime.CompilerServices;
using static System.Runtime.CompilerServices.MethodImplOptions;

namespace Emulotl.Switch;

public struct AddLane : IWordElement
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
		=> a + b;

	[MethodImpl( AggressiveInlining )]
	public static ulong ApplyWord<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
		=> Packed.Add<L>( a, b );
}

public struct SubLane : IWordElement
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
		=> a - b;

	[MethodImpl( AggressiveInlining )]
	public static ulong ApplyWord<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
		=> Packed.Subtract<L>( a, b );
}

public struct MulLane : IWordElement
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
		=> a * b;

	[MethodImpl( AggressiveInlining )]
	public static ulong ApplyWord<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
		=> Packed.Multiply<L>( a, b );
}

public struct MulAddLane : IWordElement
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
		=> d + a * b;

	[MethodImpl( AggressiveInlining )]
	public static ulong ApplyWord<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
		=> Packed.Add<L>( d, Packed.Multiply<L>( a, b ) );
}

public struct MulSubLane : IWordElement
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
		=> d - a * b;

	[MethodImpl( AggressiveInlining )]
	public static ulong ApplyWord<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
		=> Packed.Subtract<L>( d, Packed.Multiply<L>( a, b ) );
}

public interface IBits
{
	static abstract ulong Apply( ulong d, ulong a, ulong b );
}

public struct AndBits : IBits { [MethodImpl( AggressiveInlining )] public static ulong Apply( ulong d, ulong a, ulong b ) => a & b; }
public struct BicBits : IBits { [MethodImpl( AggressiveInlining )] public static ulong Apply( ulong d, ulong a, ulong b ) => a & ~b; }
public struct OrrBits : IBits { [MethodImpl( AggressiveInlining )] public static ulong Apply( ulong d, ulong a, ulong b ) => a | b; }
public struct OrnBits : IBits { [MethodImpl( AggressiveInlining )] public static ulong Apply( ulong d, ulong a, ulong b ) => a | ~b; }
public struct EorBits : IBits { [MethodImpl( AggressiveInlining )] public static ulong Apply( ulong d, ulong a, ulong b ) => a ^ b; }
public struct SelectBits : IBits { [MethodImpl( AggressiveInlining )] public static ulong Apply( ulong d, ulong a, ulong b ) => b ^ (b ^ a) & d; }
public struct InsertTrueBits : IBits { [MethodImpl( AggressiveInlining )] public static ulong Apply( ulong d, ulong a, ulong b ) => d ^ (d ^ a) & b; }
public struct InsertFalseBits : IBits { [MethodImpl( AggressiveInlining )] public static ulong Apply( ulong d, ulong a, ulong b ) => d ^ (d ^ a) & ~b; }
public struct NotBits : IBits { [MethodImpl( AggressiveInlining )] public static ulong Apply( ulong d, ulong a, ulong b ) => ~a; }
public struct OrrKeepBits : IBits { [MethodImpl( AggressiveInlining )] public static ulong Apply( ulong d, ulong a, ulong b ) => d | b; }
public struct BicKeepBits : IBits { [MethodImpl( AggressiveInlining )] public static ulong Apply( ulong d, ulong a, ulong b ) => d & ~b; }

public struct Bitwise<F> : IWordElement where F : struct, IBits
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
		=> F.Apply( d, a, b );

	[MethodImpl( AggressiveInlining )]
	public static ulong ApplyWord<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
		=> F.Apply( d, a, b );
}

public struct EqualLane : IWordElement
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
		=> Packed.All( a == b );

	[MethodImpl( AggressiveInlining )]
	public static ulong ApplyWord<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
		=> Packed.IsZero<L>( a ^ b );
}

public struct TestLane : IWordElement
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
		=> Packed.All( (a & b) != 0 );

	[MethodImpl( AggressiveInlining )]
	public static ulong ApplyWord<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
		=> ~Packed.IsZero<L>( a & b );
}

public struct GreaterLane<G> : IWordElement where G : struct, ISwitch
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
		=> Packed.All( Lane.Less<G>( Lane.Extend<G, L>( b ), Lane.Extend<G, L>( a ) ) );

	[MethodImpl( AggressiveInlining )]
	public static ulong ApplyWord<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
		=> ~Packed.AtLeast<G, L>( b, a );
}

public struct AtLeastLane<G> : IWordElement where G : struct, ISwitch
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
		=> Packed.All( !Lane.Less<G>( Lane.Extend<G, L>( a ), Lane.Extend<G, L>( b ) ) );

	[MethodImpl( AggressiveInlining )]
	public static ulong ApplyWord<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
		=> Packed.AtLeast<G, L>( a, b );
}

public struct Swapped<F> : IWordElement where F : struct, IWordElement
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
		=> F.Apply<L>( t, d, b, a );

	[MethodImpl( AggressiveInlining )]
	public static ulong ApplyWord<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
		=> F.ApplyWord<L>( t, d, b, a );
}

public struct MaxLane<G> : IWordElement where G : struct, ISwitch
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
		=> Lane.Less<G>( Lane.Extend<G, L>( a ), Lane.Extend<G, L>( b ) ) ? b : a;

	[MethodImpl( AggressiveInlining )]
	public static ulong ApplyWord<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
		=> Packed.Select( Packed.AtLeast<G, L>( a, b ), a, b );
}

public struct MinLane<G> : IWordElement where G : struct, ISwitch
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
		=> Lane.Less<G>( Lane.Extend<G, L>( a ), Lane.Extend<G, L>( b ) ) ? a : b;

	[MethodImpl( AggressiveInlining )]
	public static ulong ApplyWord<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
		=> Packed.Select( Packed.AtLeast<G, L>( a, b ), b, a );
}

public struct DifferenceLane<G, P> : IWordElement where G : struct, ISwitch where P : struct, ISwitch
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
	{
		a = Lane.Extend<G, L>( a );
		b = Lane.Extend<G, L>( b );
		ulong difference = Lane.Less<G>( a, b ) ? b - a : a - b;
		return typeof( P ) == typeof( Yes ) ? d + difference : difference;
	}

	[MethodImpl( AggressiveInlining )]
	public static ulong ApplyWord<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
	{
		ulong difference = Packed.Difference<G, L>( a, b );
		return typeof( P ) == typeof( Yes ) ? Packed.Add<L>( d, difference ) : difference;
	}
}

public struct HalvingAddLane<G, R> : IWordElement where G : struct, ISwitch where R : struct, ISwitch
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
	{
		ulong sum = Lane.Extend<G, L>( a ) + Lane.Extend<G, L>( b ) + (typeof( R ) == typeof( Yes ) ? 1UL : 0);
		return typeof( G ) == typeof( Yes ) ? (ulong)((long)sum >> 1) : sum >> 1;
	}

	[MethodImpl( AggressiveInlining )]
	public static ulong ApplyWord<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
		=> Packed.Halve<G, R, L>( a, b );
}

public struct HalvingSubLane<G> : IWordElement where G : struct, ISwitch
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
		=> (ulong)((long)(Lane.Extend<G, L>( a ) - Lane.Extend<G, L>( b )) >> 1);

	[MethodImpl( AggressiveInlining )]
	public static ulong ApplyWord<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
		=> Packed.HalveDifference<G, L>( a, b );
}

public struct SaturatingAddLane<G> : IWordElement where G : struct, ISwitch
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
		=> Lane.Saturate<G, L>( t, Lanes.Exact<G, L>( a ) + Lanes.Exact<G, L>( b ) );

	[MethodImpl( AggressiveInlining )]
	public static ulong ApplyWord<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
		=> Packed.AddSaturated<G, L>( t, a, b );
}

public struct SaturatingSubLane<G> : IWordElement where G : struct, ISwitch
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
		=> Lane.Saturate<G, L>( t, Lanes.Exact<G, L>( a ) - Lanes.Exact<G, L>( b ) );

	[MethodImpl( AggressiveInlining )]
	public static ulong ApplyWord<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
		=> Packed.SubtractSaturated<G, L>( t, a, b );
}

public struct SaturatingMixLane<G> : IElement where G : struct, ISwitch
{
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
		=> typeof( G ) == typeof( Yes )
			? Lane.Saturate<Yes, L>( t, Lanes.Exact<Yes, L>( d ) + Lanes.Exact<No, L>( a ) )
			: Lane.Saturate<No, L>( t, Lanes.Exact<No, L>( d ) + Lanes.Exact<Yes, L>( a ) );
}

public static class Lanes
{
	[MethodImpl( AggressiveInlining )]
	public static Int128 Exact<G, L>( ulong value ) where G : struct, ISwitch where L : struct, ILane
		=> typeof( G ) == typeof( Yes ) ? Lane.Signed<L>( value ) : (Int128)(value & L.Mask);

	public static ulong Shift<G, R, C, L>( ArmThread t, ulong value, int shift ) where G : struct, ISwitch where R : struct, ISwitch where C : struct, ISwitch where L : struct, ILane
	{
		if ( shift >= 0 )
		{
			if ( typeof( C ) != typeof( Yes ) )
				return shift >= L.Bits ? 0 : value << shift;

			Int128 exact = Exact<G, L>( value );
			if ( exact == 0 )
				return 0;

			return Lane.Saturate<G, L>( t, shift < L.Bits ? exact << shift : exact < 0 ? Int128.MinValue : Int128.MaxValue );
		}

		int down = -shift;
		if ( typeof( R ) == typeof( Yes ) )
			return down > 65 ? 0 : (ulong)(Exact<G, L>( value ) + (Int128.One << (down - 1)) >> down);

		return typeof( G ) == typeof( Yes )
			? (ulong)(Lane.Signed<L>( value ) >> Math.Min( down, 63 ))
			: down >= L.Bits ? 0 : (value & L.Mask) >> down;
	}
}

public struct ShiftLane<G, R, C> : IElement where G : struct, ISwitch where R : struct, ISwitch where C : struct, ISwitch
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane => Lanes.Shift<G, R, C, L>( t, a, (sbyte)b );
}

public struct ShiftLeftUnsigned : IElement
{
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane => Lane.Saturate<No, L>( t, Lanes.Exact<Yes, L>( a ) << (int)b );
}

public struct ShiftRightLane<G, R, P> : IWordElement where G : struct, ISwitch where R : struct, ISwitch where P : struct, ISwitch
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
	{
		int shift = (int)b;
		ulong value = Lane.Extend<G, L>( a );
		ulong result = typeof( G ) == typeof( Yes ) ? (ulong)((long)value >> Math.Min( shift, 63 )) : shift == 64 ? 0 : value >> shift;
		if ( typeof( R ) == typeof( Yes ) ) result += value >> (shift - 1) & 1;
		return typeof( P ) == typeof( Yes ) ? d + result : result;
	}

	[MethodImpl( AggressiveInlining )]
	public static ulong ApplyWord<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
	{
		ulong shifted = Packed.ShiftRight<G, R, L>( a, (int)b );
		return typeof( P ) == typeof( Yes ) ? Packed.Add<L>( d, shifted ) : shifted;
	}
}

public struct ShiftLeftLane : IWordElement
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
		=> a << (int)b;

	[MethodImpl( AggressiveInlining )]
	public static ulong ApplyWord<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
		=> (a & Lane.Repeat<L>( L.Mask >> (int)b )) << (int)b;
}

public struct ShiftLeftInsert : IWordElement
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
		=> a << (int)b | d & (1UL << (int)b) - 1;

	[MethodImpl( AggressiveInlining )]
	public static ulong ApplyWord<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
		=> Packed.Select( Lane.Repeat<L>( L.Mask << (int)b ), a << (int)b, d );
}

public struct ShiftRightInsert : IWordElement
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
	{
		int shift = (int)b;
		if ( shift == L.Bits ) return d;
		ulong mask = L.Mask >> shift;
		return d & ~mask | a >> shift;
	}

	[MethodImpl( AggressiveInlining )]
	public static ulong ApplyWord<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
		=> (int)b == L.Bits ? d : Packed.Select( Lane.Repeat<L>( L.Mask >> (int)b ), a >> (int)b, d );
}

public struct DoublingHigh<R> : IElement where R : struct, ISwitch
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
	{
		long product = Lane.Signed<L>( a ) * Lane.Signed<L>( b ) + (typeof( R ) == typeof( Yes ) ? 1L << (L.Bits - 2) : 0) >> (L.Bits - 1);
		if ( product <= (long)(L.Mask >> 1) )
			return (ulong)product;

		t.Fpsr |= Lane.Saturated;
		return L.Mask >> 1;
	}
}

public struct DoublingLong<P, M> : IWideElement where P : struct, ISwitch where M : struct, ISwitch
{
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
	{
		Int128 product = 2 * (Int128)(long)a * (long)b;
		ulong value = typeof( L ) == typeof( LaneH ) ? Lane.Saturate<Yes, LaneS>( t, product ) : Lane.Saturate<Yes, LaneD>( t, product );
		if ( typeof( P ) != typeof( Yes ) && typeof( M ) != typeof( Yes ) )
			return value;

		Int128 old = typeof( L ) == typeof( LaneH ) ? (int)d : (long)d;
		Int128 change = typeof( L ) == typeof( LaneH ) ? (int)value : (long)value;
		Int128 sum = typeof( M ) == typeof( Yes ) ? old - change : old + change;
		return typeof( L ) == typeof( LaneH ) ? Lane.Saturate<Yes, LaneS>( t, sum ) : Lane.Saturate<Yes, LaneD>( t, sum );
	}
}

public struct PolynomialMul : IElement, IWideElement
{
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
	{
		ulong result = 0;
		for ( int bit = 0; bit < 8; bit++ )
		{
			if ( (b >> bit & 1) != 0 )
				result ^= a << bit;
		}

		return result;
	}
}

public struct AbsLane : IWordElement
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
	{
		long value = Lane.Signed<L>( a );
		return (ulong)(value < 0 ? -value : value);
	}

	[MethodImpl( AggressiveInlining )]
	public static ulong ApplyWord<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
	{
		ulong negative = Packed.Fill<L>( a & Packed.Tops<L>() );
		return Packed.Subtract<L>( a ^ negative, negative );
	}
}

public struct NegLane : IWordElement
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
		=> 0 - a;

	[MethodImpl( AggressiveInlining )]
	public static ulong ApplyWord<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
		=> Packed.Subtract<L>( 0, a );
}

public struct SaturatingAbs : IElement
{
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane => Lane.Saturate<Yes, L>( t, Int128.Abs( Lane.Signed<L>( a ) ) );
}

public struct SaturatingNeg : IElement
{
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane => Lane.Saturate<Yes, L>( t, -(Int128)Lane.Signed<L>( a ) );
}

public struct CountOnes : IElement
{
	[MethodImpl( AggressiveInlining )] public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane => (ulong)BitOperations.PopCount( a );
}

public struct CountZerosLane : IElement
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane => (ulong)(BitOperations.LeadingZeroCount( a ) - (64 - L.Bits));
}

public struct CountSignsLane : IElement
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
	{
		ulong value = (ulong)Lane.Signed<L>( a );
		return (ulong)(BitOperations.LeadingZeroCount( (value ^ (ulong)((long)value >> 63)) << 1 | 1 ) - (64 - L.Bits));
	}
}

public struct ReverseBitsLane : IElement
{
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane => Alu.Reverse( a ) >> (64 - L.Bits);
}

public struct ReverseLanes<K> : IElement where K : struct, ILane
{
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
	{
		ulong result = 0;
		for ( int bit = 0; bit < L.Bits; bit += K.Bits )
			result |= (a >> bit & K.Mask) << (L.Bits - K.Bits - bit);
		return result;
	}
}

public struct PolynomialLong<U, D, N, M> : IShared where U : struct, ISwitch where D : struct, IIndex where N : struct, IIndex where M : struct, IIndex
{
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		ulong a = v[N.Of( ref i ) * 2 + (typeof( U ) == typeof( Yes ) ? 1 : 0)];
		ulong b = v[M.Of( ref i ) * 2 + (typeof( U ) == typeof( Yes ) ? 1 : 0)];
		ulong low = 0;
		ulong high = 0;
		for ( int bit = 0; bit < 64; bit++ )
		{
			if ( (b >> bit & 1) == 0 )
				continue;

			low ^= a << bit;
			if ( bit > 0 ) high ^= a >> (64 - bit);
		}

		Vector.Set( v, D.Of( ref i ), low, high );
	}
}
