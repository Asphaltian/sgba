using System.Numerics;
using System.Runtime.CompilerServices;
using static System.Runtime.CompilerServices.MethodImplOptions;

namespace Emulotl.Switch;

public static class Packed
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Tops<L>() where L : struct, ILane => Lane.Repeat<L>( 1UL << (L.Bits - 1) );

	[MethodImpl( AggressiveInlining )]
	public static ulong Add<L>( ulong a, ulong b ) where L : struct, ILane
	{
		if ( typeof( L ) == typeof( LaneD ) ) return a + b;
		ulong tops = Tops<L>();
		return (a & ~tops) + (b & ~tops) ^ (a ^ b) & tops;
	}

	[MethodImpl( AggressiveInlining )]
	public static ulong Subtract<L>( ulong a, ulong b ) where L : struct, ILane
	{
		if ( typeof( L ) == typeof( LaneD ) ) return a - b;
		ulong tops = Tops<L>();
		return (a | tops) - (b & ~tops) ^ (a ^ ~b) & tops;
	}

	[MethodImpl( AggressiveInlining )]
	public static ulong IsZero<L>( ulong a ) where L : struct, ILane
	{
		if ( typeof( L ) == typeof( LaneD ) ) return a == 0 ? ulong.MaxValue : 0;
		ulong tops = Tops<L>();
		ulong zero = ~((a & ~tops) + ~tops | a) & tops;
		return (zero >> (L.Bits - 1)) * L.Mask;
	}

	[MethodImpl( AggressiveInlining )]
	public static ulong All( bool condition ) => condition ? ulong.MaxValue : 0;
}

public struct AddLane : IWordElement, IWideElement
{
	[MethodImpl( AggressiveInlining )] public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane => a + b;
	public static bool Whole { [MethodImpl( AggressiveInlining )] get => true; }
	[MethodImpl( AggressiveInlining )] public static ulong ApplyWord<L>( ulong d, ulong a, ulong b ) where L : struct, ILane => Packed.Add<L>( a, b );
}

public struct SubLane : IWordElement, IWideElement
{
	[MethodImpl( AggressiveInlining )] public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane => a - b;
	public static bool Whole { [MethodImpl( AggressiveInlining )] get => true; }
	[MethodImpl( AggressiveInlining )] public static ulong ApplyWord<L>( ulong d, ulong a, ulong b ) where L : struct, ILane => Packed.Subtract<L>( a, b );
}

public struct MulLane : IElement, IWideElement
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane => a * b;
}

public struct MulAddLane : IElement, IWideElement
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane => d + a * b;
}

public struct MulSubLane : IElement, IWideElement
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane => d - a * b;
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
	[MethodImpl( AggressiveInlining )] public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane => F.Apply( d, a, b );
	public static bool Whole { [MethodImpl( AggressiveInlining )] get => true; }
	[MethodImpl( AggressiveInlining )] public static ulong ApplyWord<L>( ulong d, ulong a, ulong b ) where L : struct, ILane => F.Apply( d, a, b );
}

public struct EqualLane : IWordElement
{
	[MethodImpl( AggressiveInlining )] public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane => Packed.All( a == b );
	public static bool Whole { [MethodImpl( AggressiveInlining )] get => true; }
	[MethodImpl( AggressiveInlining )] public static ulong ApplyWord<L>( ulong d, ulong a, ulong b ) where L : struct, ILane => Packed.IsZero<L>( a ^ b );
}

public struct TestLane : IWordElement
{
	[MethodImpl( AggressiveInlining )] public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane => Packed.All( (a & b) != 0 );
	public static bool Whole { [MethodImpl( AggressiveInlining )] get => true; }
	[MethodImpl( AggressiveInlining )] public static ulong ApplyWord<L>( ulong d, ulong a, ulong b ) where L : struct, ILane => ~Packed.IsZero<L>( a & b );
}

public struct GreaterLane<G> : IElement where G : struct, ISwitch
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
		=> Packed.All( Lane.Less<G>( Lane.Extend<G, L>( b ), Lane.Extend<G, L>( a ) ) );
}

public struct AtLeastLane<G> : IElement where G : struct, ISwitch
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
		=> Packed.All( !Lane.Less<G>( Lane.Extend<G, L>( a ), Lane.Extend<G, L>( b ) ) );
}

public struct Swapped<F> : IElement where F : struct, IElement
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane => F.Apply<L>( t, d, b, a );
}

public struct MaxLane<G> : IElement where G : struct, ISwitch
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
		=> Lane.Less<G>( Lane.Extend<G, L>( a ), Lane.Extend<G, L>( b ) ) ? b : a;
}

public struct MinLane<G> : IElement where G : struct, ISwitch
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
		=> Lane.Less<G>( Lane.Extend<G, L>( a ), Lane.Extend<G, L>( b ) ) ? a : b;
}

public struct DifferenceLane<G, P> : IElement where G : struct, ISwitch where P : struct, ISwitch
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
	{
		a = Lane.Extend<G, L>( a );
		b = Lane.Extend<G, L>( b );
		ulong difference = Lane.Less<G>( a, b ) ? b - a : a - b;
		return typeof( P ) == typeof( Yes ) ? d + difference : difference;
	}
}

public struct WideDifference<G, P> : IWideElement where G : struct, ISwitch where P : struct, ISwitch
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
	{
		ulong difference = Lane.Less<G>( a, b ) ? b - a : a - b;
		return typeof( P ) == typeof( Yes ) ? d + difference : difference;
	}
}

public struct HalvingAddLane<G, R> : IElement where G : struct, ISwitch where R : struct, ISwitch
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
	{
		ulong sum = Lane.Extend<G, L>( a ) + Lane.Extend<G, L>( b ) + (typeof( R ) == typeof( Yes ) ? 1UL : 0);
		return typeof( G ) == typeof( Yes ) ? (ulong)((long)sum >> 1) : sum >> 1;
	}
}

public struct HalvingSubLane<G> : IElement where G : struct, ISwitch
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
		=> (ulong)((long)(Lane.Extend<G, L>( a ) - Lane.Extend<G, L>( b )) >> 1);
}

public struct SaturatingAddLane<G> : IElement where G : struct, ISwitch
{
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
		=> Lane.Saturate<G, L>( t, Lanes.Exact<G, L>( a ) + Lanes.Exact<G, L>( b ) );
}

public struct SaturatingSubLane<G> : IElement where G : struct, ISwitch
{
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
		=> Lane.Saturate<G, L>( t, Lanes.Exact<G, L>( a ) - Lanes.Exact<G, L>( b ) );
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

			if ( value == 0 )
				return 0;

			return Lane.Saturate<G, L>( t, Exact<G, L>( value ) << Math.Min( shift, L.Bits ) );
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

public struct ShiftRightLane<G, R, P> : IElement where G : struct, ISwitch where R : struct, ISwitch where P : struct, ISwitch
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
}

public struct ShiftLeftLane : IWordElement
{
	[MethodImpl( AggressiveInlining )] public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane => a << (int)b;
	public static bool Whole { [MethodImpl( AggressiveInlining )] get => true; }
	[MethodImpl( AggressiveInlining )] public static ulong ApplyWord<L>( ulong d, ulong a, ulong b ) where L : struct, ILane => (a & Lane.Repeat<L>( L.Mask >> (int)b )) << (int)b;
}

public struct ShiftLeftInsert : IElement
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane => a << (int)b | d & (1UL << (int)b) - 1;
}

public struct ShiftRightInsert : IElement
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
	{
		int shift = (int)b;
		if ( shift == L.Bits ) return d;
		ulong mask = L.Mask >> shift;
		return d & ~mask | a >> shift;
	}
}

public struct DoublingHigh<R> : IElement where R : struct, ISwitch
{
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
		=> Lane.Saturate<Yes, L>( t, 2 * Lanes.Exact<Yes, L>( a ) * Lanes.Exact<Yes, L>( b ) + (typeof( R ) == typeof( Yes ) ? Int128.One << (L.Bits - 1) : 0) >> L.Bits );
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

public struct ShiftFirst : IWideElement
{
	[MethodImpl( AggressiveInlining )] public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane => a << (int)b;
}

public struct AbsLane : IElement
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
	{
		long value = Lane.Signed<L>( a );
		return (ulong)(value < 0 ? -value : value);
	}
}

public struct NegLane : IElement
{
	[MethodImpl( AggressiveInlining )] public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane => 0 - a;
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
