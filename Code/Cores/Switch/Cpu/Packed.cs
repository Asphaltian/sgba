using System.Numerics;
using System.Runtime.CompilerServices;
using static System.Runtime.CompilerServices.MethodImplOptions;

namespace Emulotl.Switch;

public static class Packed
{
	private const ulong EvenBytes = 0x00FF00FF00FF00FF;
	private const ulong EvenHalves = 0x0000FFFF0000FFFF;

	[MethodImpl( AggressiveInlining )]
	public static ulong Tops<L>() where L : struct, ILane => Lane.Repeat<L>( 1UL << (L.Bits - 1) );

	[MethodImpl( AggressiveInlining )]
	public static ulong Ones<L>() where L : struct, ILane => Lane.Repeat<L>( 1 );

	[MethodImpl( AggressiveInlining )]
	public static ulong Fill<L>( ulong tops ) where L : struct, ILane => (tops << 1) - (tops >> (L.Bits - 1));

	[MethodImpl( AggressiveInlining )]
	public static ulong All( bool condition ) => condition ? ulong.MaxValue : 0;

	[MethodImpl( AggressiveInlining )]
	public static ulong Bias<G, L>( ulong a ) where G : struct, ISwitch where L : struct, ILane => typeof( G ) == typeof( Yes ) ? a ^ Tops<L>() : a;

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
		return Fill<L>( ~((a & ~tops) + ~tops | a) & tops );
	}

	[MethodImpl( AggressiveInlining )]
	public static ulong AtLeast<G, L>( ulong a, ulong b ) where G : struct, ISwitch where L : struct, ILane
	{
		ulong tops = Tops<L>();
		ulong low = (a | tops) - (b & ~tops);
		ulong high = typeof( G ) == typeof( Yes ) ? ~a & b : a & ~b;
		return Fill<L>( (high | ~(a ^ b) & low) & tops );
	}

	[MethodImpl( AggressiveInlining )]
	public static ulong Select( ulong mask, ulong a, ulong b ) => b ^ (a ^ b) & mask;

	[MethodImpl( AggressiveInlining )]
	public static ulong Difference<G, L>( ulong a, ulong b ) where G : struct, ISwitch where L : struct, ILane
	{
		ulong swap = (a ^ b) & ~AtLeast<G, L>( a, b );
		return Subtract<L>( a ^ swap, b ^ swap );
	}

	[MethodImpl( AggressiveInlining )]
	public static ulong Halve<G, R, L>( ulong a, ulong b ) where G : struct, ISwitch where R : struct, ISwitch where L : struct, ILane
	{
		a = Bias<G, L>( a );
		b = Bias<G, L>( b );
		ulong half = (a ^ b) >> 1 & ~Tops<L>();
		return Bias<G, L>( typeof( R ) == typeof( Yes ) ? (a | b) - half : (a & b) + half );
	}

	[MethodImpl( AggressiveInlining )]
	public static ulong HalveDifference<G, L>( ulong a, ulong b ) where G : struct, ISwitch where L : struct, ILane
	{
		a = Bias<G, L>( a );
		b = Bias<G, L>( b );
		return Subtract<L>( (a ^ b) >> 1 & ~Tops<L>(), ~a & b );
	}

	[MethodImpl( AggressiveInlining )]
	private static ulong Limit<G, L>( ArmThread t, ulong value, ulong a, ulong lost ) where G : struct, ISwitch where L : struct, ILane
	{
		if ( lost == 0 )
			return value;

		t.Fpsr |= Lane.Saturated;
		ulong limit = typeof( G ) == typeof( Yes ) ? Fill<L>( a & Tops<L>() ) ^ ~Tops<L>() : a;
		return Select( Fill<L>( lost ), limit, value );
	}

	[MethodImpl( AggressiveInlining )]
	public static ulong AddSaturated<G, L>( ArmThread t, ulong a, ulong b ) where G : struct, ISwitch where L : struct, ILane
	{
		ulong sum = Add<L>( a, b );
		return typeof( G ) == typeof( Yes )
			? Limit<G, L>( t, sum, a, ~(a ^ b) & (a ^ sum) & Tops<L>() )
			: Limit<G, L>( t, sum, ulong.MaxValue, (a & b | (a | b) & ~sum) & Tops<L>() );
	}

	[MethodImpl( AggressiveInlining )]
	public static ulong SubtractSaturated<G, L>( ArmThread t, ulong a, ulong b ) where G : struct, ISwitch where L : struct, ILane
	{
		ulong difference = Subtract<L>( a, b );
		return typeof( G ) == typeof( Yes )
			? Limit<G, L>( t, difference, a, (a ^ b) & (a ^ difference) & Tops<L>() )
			: Limit<G, L>( t, difference, 0, (~a & b | (~a | b) & difference) & Tops<L>() );
	}

	[MethodImpl( AggressiveInlining )]
	public static ulong ShiftRight<G, R, L>( ulong a, int shift ) where G : struct, ISwitch where R : struct, ISwitch where L : struct, ILane
	{
		ulong rounding = typeof( R ) == typeof( Yes ) ? a >> (shift - 1) & Ones<L>() : 0;
		if ( typeof( G ) != typeof( Yes ) )
			return shift == L.Bits ? rounding : (a >> shift & Lane.Repeat<L>( L.Mask >> shift )) + rounding;

		if ( shift == L.Bits )
			return typeof( R ) == typeof( Yes ) ? 0 : Fill<L>( a & Tops<L>() );

		ulong tops = Tops<L>();
		ulong shifted = (a ^ tops) >> shift & Lane.Repeat<L>( L.Mask >> shift );
		return (shifted | tops) - (tops >> shift) + rounding ^ tops;
	}

	[MethodImpl( AggressiveInlining )]
	public static ulong Multiply<L>( ulong a, ulong b ) where L : struct, ILane
	{
		if ( typeof( L ) == typeof( LaneD ) )
			return a * b;
		if ( typeof( L ) == typeof( LaneS ) )
			return (uint)a * (uint)b | (a >> 32) * (b >> 32) << 32;
		if ( typeof( L ) == typeof( LaneB ) )
			return Multiply<LaneH>( a, b ) & EvenBytes | (Multiply<LaneH>( a >> 8, b >> 8 ) & EvenBytes) << 8;

		if ( BitOperations.RotateRight( b, 16 ) == b )
			return (a & EvenHalves) * (ushort)b & EvenHalves | ((a >> 16 & EvenHalves) * (ushort)b & EvenHalves) << 16;

		return (ushort)((uint)a * (uint)b)
			| (ulong)(ushort)((uint)(a >> 16) * (uint)(b >> 16)) << 16
			| (ulong)(ushort)((uint)(a >> 32) * (uint)(b >> 32)) << 32
			| (a >> 48) * (b >> 48) << 48;
	}

	[MethodImpl( AggressiveInlining )]
	public static ulong Extend<G, L>( ulong a ) where G : struct, ISwitch where L : struct, ILane
	{
		if ( typeof( L ) == typeof( LaneS ) )
			return typeof( G ) == typeof( Yes ) ? (ulong)(int)a : (uint)a;

		a &= typeof( L ) == typeof( LaneB ) ? EvenBytes : EvenHalves;
		if ( typeof( G ) != typeof( Yes ) )
			return a;
		return typeof( L ) == typeof( LaneB ) ? a | (a & 0x0080008000800080) * 0x1FE : a | (a & 0x0000800000008000) * 0x1FFFE;
	}

	[MethodImpl( AggressiveInlining )]
	public static ulong Widen<G, L>( ulong a ) where G : struct, ISwitch where L : struct, ILane
	{
		if ( typeof( L ) != typeof( LaneS ) )
			a = (uint)a | a << 16;
		if ( typeof( L ) == typeof( LaneB ) )
			a = a & EvenHalves | (a & EvenHalves) << 8;
		return Extend<G, L>( a );
	}

	[MethodImpl( AggressiveInlining )]
	public static ulong Narrow<L>( ulong a ) where L : struct, ILane
	{
		if ( typeof( L ) == typeof( LaneB ) )
		{
			a &= EvenBytes;
			a = (a | a >> 8) & EvenHalves;
			return (uint)(a | a >> 16);
		}

		if ( typeof( L ) == typeof( LaneH ) )
			a = a & 0xFFFF | a >> 16 & 0xFFFF0000;
		return (uint)a;
	}

	[MethodImpl( AggressiveInlining )]
	public static ulong Narrow<L>( ulong low, ulong high ) where L : struct, ILane => Narrow<L>( low ) | Narrow<L>( high ) << 32;

	[MethodImpl( AggressiveInlining )]
	public static ulong Clamp<G, T, L, W>( ArmThread t, ulong a ) where G : struct, ISwitch where T : struct, ISwitch where L : struct, ILane where W : struct, ILane
	{
		ulong high = Lane.Repeat<W>( ~L.Mask );
		ulong negative = typeof( G ) == typeof( Yes ) ? Fill<W>( a & Tops<W>() ) : 0;
		ulong lost;
		if ( typeof( T ) == typeof( Yes ) )
		{
			lost = Add<W>( a, Lane.Repeat<W>( L.Mask / 2 + 1 ) ) & high;
			if ( lost == 0 )
				return a;
			a = Select( IsZero<W>( lost ), a, negative ^ Lane.Repeat<W>( L.Mask >> 1 ) );
		}
		else
		{
			lost = a & high;
			if ( lost == 0 )
				return a;
			a = (a | ~IsZero<W>( lost )) & ~negative;
		}

		t.Fpsr |= Lane.Saturated;
		return a;
	}
}
