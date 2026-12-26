using System.Numerics;
using System.Runtime.CompilerServices;
using static System.Runtime.CompilerServices.MethodImplOptions;

namespace Emulotl.Switch;

public static class Fp
{
	private static readonly int[] _roots = Enumerable.Range( 0, 512 ).Select( scaled => scaled < 128 ? 0 : FindRoot( scaled ) ).ToArray();

	public const uint DefaultNan32 = 0x7FC00000;
	public const ulong DefaultNan64 = 0x7FF8000000000000;
	private const uint Quiet32 = 1u << 22;
	private const ulong Quiet64 = 1UL << 51;
	private const uint DefaultNanMode = 1u << 25;
	private const uint FlushMode = 1u << 24;
	private const uint SmallestSingle = 1u << 23;
	private const ulong SmallestDouble = 1UL << 52;

	[MethodImpl( AggressiveInlining )]
	public static float F32( ulong bits ) => BitConverter.UInt32BitsToSingle( (uint)bits );

	[MethodImpl( AggressiveInlining )]
	public static double F64( ulong bits ) => BitConverter.UInt64BitsToDouble( bits );

	[MethodImpl( AggressiveInlining )]
	public static ulong Bits( float value ) => BitConverter.SingleToUInt32Bits( value );

	[MethodImpl( AggressiveInlining )]
	public static ulong Bits( double value ) => BitConverter.DoubleToUInt64Bits( value );

	[MethodImpl( AggressiveInlining )]
	public static bool IsNan<L>( ulong value ) where L : struct, ILane => typeof( L ) == typeof( LaneS ) ? float.IsNaN( F32( value ) ) : double.IsNaN( F64( value ) );

	[MethodImpl( AggressiveInlining )]
	private static bool IsSubnormal<L>( ulong value ) where L : struct, ILane
		=> typeof( L ) == typeof( LaneS ) ? ((uint)value << 1) - 1 < (SmallestSingle << 1) - 1 : (value << 1) - 1 < (SmallestDouble << 1) - 1;

	[MethodImpl( AggressiveInlining )]
	public static bool NeedsExact<F, L>( ulong result, ulong a, ulong b ) where F : struct, IElement where L : struct, ILane
		=> IsNan<L>( result ) || F.IsSensitive && (IsSubnormal<L>( result ) || IsSubnormal<L>( a ) || IsSubnormal<L>( b ));

	[MethodImpl( AggressiveInlining )]
	public static ulong Flush<L>( ArmThread t, ulong value ) where L : struct, ILane => IsSubnormal<L>( value ) ? FlushSubnormal<L>( t, value ) : value;

	[MethodImpl( NoInlining )]
	private static ulong FlushSubnormal<L>( ArmThread t, ulong value ) where L : struct, ILane => (t.Fpcr & FlushMode) != 0 ? value & Sign<L>() : value;

	[MethodImpl( AggressiveInlining )]
	public static ulong Checked<L>( ArmThread t, ulong result, ulong a, ulong b ) where L : struct, ILane => IsNan<L>( result ) ? PickNan<L>( t, a, b ) : Flush<L>( t, result );

	[MethodImpl( AggressiveInlining )]
	public static ulong Compute<F, L>( ArmThread t, ulong a, ulong b ) where F : struct, IFloatElement where L : struct, ILane
	{
		a = Flush<L>( t, a );
		b = Flush<L>( t, b );
		return Checked<L>( t, F.Compute<L>( 0, a, b ), a, b );
	}

	[MethodImpl( AggressiveInlining )]
	public static bool Less<L>( ulong a, ulong b ) where L : struct, ILane => typeof( L ) == typeof( LaneS ) ? F32( a ) < F32( b ) : F64( a ) < F64( b );

	[MethodImpl( AggressiveInlining )]
	public static bool AtMost<L>( ulong a, ulong b ) where L : struct, ILane => typeof( L ) == typeof( LaneS ) ? F32( a ) <= F32( b ) : F64( a ) <= F64( b );

	[MethodImpl( AggressiveInlining )]
	public static bool Same<L>( ulong a, ulong b ) where L : struct, ILane => typeof( L ) == typeof( LaneS ) ? F32( a ) == F32( b ) : F64( a ) == F64( b );

	[MethodImpl( AggressiveInlining )]
	public static ulong Sign<L>() where L : struct, ILane => 1UL << (L.Bits - 1);

	public static ulong DefaultNan<L>() where L : struct, ILane => typeof( L ) == typeof( LaneS ) ? DefaultNan32 : DefaultNan64;

	public static bool IsSignaling<L>( ulong value ) where L : struct, ILane => IsNan<L>( value ) && (value & (typeof( L ) == typeof( LaneS ) ? Quiet32 : Quiet64)) == 0;

	private static ulong Quieted<L>( ArmThread t, ulong value ) where L : struct, ILane
		=> (t.Fpcr & DefaultNanMode) != 0 ? DefaultNan<L>() : value | (typeof( L ) == typeof( LaneS ) ? Quiet32 : Quiet64);

	[MethodImpl( NoInlining )]
	public static ulong PickNan<L>( ArmThread t, ulong a, ulong b ) where L : struct, ILane
	{
		if ( IsSignaling<L>( a ) ) return Quieted<L>( t, a );
		if ( IsSignaling<L>( b ) ) return Quieted<L>( t, b );
		if ( IsNan<L>( a ) ) return Quieted<L>( t, a );
		if ( IsNan<L>( b ) ) return Quieted<L>( t, b );
		return DefaultNan<L>();
	}

	[MethodImpl( NoInlining )]
	private static ulong PickNan<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
	{
		ulong exponent = typeof( L ) == typeof( LaneS ) ? 0x7F800000UL : 0x7FF0000000000000UL;
		ulong magnitude = ~Sign<L>() & L.Mask;
		bool invalid = (a & magnitude) == exponent && (b & magnitude) == 0 || (a & magnitude) == 0 && (b & magnitude) == exponent;
		if ( IsNan<L>( d ) && !IsSignaling<L>( d ) && invalid ) return DefaultNan<L>();
		if ( IsSignaling<L>( d ) ) return Quieted<L>( t, d );
		if ( IsSignaling<L>( a ) ) return Quieted<L>( t, a );
		if ( IsSignaling<L>( b ) ) return Quieted<L>( t, b );
		if ( IsNan<L>( d ) ) return Quieted<L>( t, d );
		if ( IsNan<L>( a ) ) return Quieted<L>( t, a );
		if ( IsNan<L>( b ) ) return Quieted<L>( t, b );
		return DefaultNan<L>();
	}

	[MethodImpl( NoInlining )]
	public static float Exact<F>( ArmThread t, float a, float b ) where F : struct, IElement => F32( F.Apply<LaneS>( t, 0, Bits( a ), Bits( b ) ) );

	[MethodImpl( NoInlining )]
	public static float Exact<P, G>( ArmThread t, float a, float b, float addend ) where P : struct, ISwitch where G : struct, ISwitch
		=> F32( MulAdd<LaneS>( t, Bits( addend ) ^ (typeof( G ) == typeof( Yes ) ? Sign<LaneS>() : 0), Bits( a ) ^ (typeof( P ) == typeof( Yes ) ? Sign<LaneS>() : 0), Bits( b ) ) );

	private static ulong Operand<L>( ulong[] v, int registers, int place ) where L : struct, ILane => v[(registers >> place & 31) * 2] & L.Mask;

	[MethodImpl( NoInlining )]
	public static void Exact<F, L>( ArmThread t, ulong[] v, int registers ) where F : struct, IElement where L : struct, ILane
		=> v[(registers & 31) * 2] = F.Apply<L>( t, 0, Operand<L>( v, registers, 8 ), Operand<L>( v, registers, 16 ) ) & L.Mask;

	[MethodImpl( NoInlining )]
	public static void Exact<P, G, L>( ArmThread t, ulong[] v, int registers ) where P : struct, ISwitch where G : struct, ISwitch where L : struct, ILane
	{
		ulong a = Operand<L>( v, registers, 8 ) ^ (typeof( P ) == typeof( Yes ) ? Sign<L>() : 0);
		ulong addend = Operand<L>( v, registers, 24 ) ^ (typeof( G ) == typeof( Yes ) ? Sign<L>() : 0);
		v[(registers & 31) * 2] = MulAdd<L>( t, addend, a, Operand<L>( v, registers, 16 ) );
	}

	[MethodImpl( AggressiveInlining )]
	public static ulong Fused<L>( ulong d, ulong a, ulong b ) where L : struct, ILane
		=> typeof( L ) == typeof( LaneS ) ? Bits( MathF.FusedMultiplyAdd( F32( a ), F32( b ), F32( d ) ) ) : Bits( Math.FusedMultiplyAdd( F64( a ), F64( b ), F64( d ) ) );

	[MethodImpl( AggressiveInlining )]
	public static ulong MulAdd<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
	{
		d = Flush<L>( t, d );
		a = Flush<L>( t, a );
		b = Flush<L>( t, b );
		ulong result = Fused<L>( d, a, b );
		return IsNan<L>( result ) ? PickNan<L>( t, d, a, b ) : Flush<L>( t, result );
	}

	public static Rounding Current( ArmThread t ) => (t.Fpcr >> 22 & 3) switch { 0 => Rounding.Even, 1 => Rounding.Up, 2 => Rounding.Down, _ => Rounding.Zero };

	public static double Round( double value, Rounding mode ) => mode switch
	{
		Rounding.Even => Math.Round( value, MidpointRounding.ToEven ),
		Rounding.Away => Math.Round( value, MidpointRounding.AwayFromZero ),
		Rounding.Up => Math.Ceiling( value ),
		Rounding.Down => Math.Floor( value ),
		_ => Math.Truncate( value ),
	};

	public static ulong ToInteger<S>( double value, bool signed ) where S : struct, ISize
	{
		if ( double.IsNaN( value ) ) return 0;
		if ( typeof( S ) == typeof( X ) )
		{
			if ( signed )
				return value >= 9223372036854775808.0 ? long.MaxValue : value < -9223372036854775808.0 ? 1UL << 63 : (ulong)(long)value;
			return value >= 18446744073709551616.0 ? ulong.MaxValue : value <= 0 ? 0 : (ulong)value;
		}

		if ( signed )
			return value >= 2147483648.0 ? int.MaxValue : value < -2147483648.0 ? 1U << 31 : (uint)(int)value;
		return value >= 4294967296.0 ? uint.MaxValue : value <= 0 ? 0 : (uint)value;
	}

	public static ulong FromHalf<L>( ArmThread t, ulong half ) where L : struct, ILane
	{
		ulong sign = (half >> 15 & 1) << (L.Bits - 1);
		int exponent = (int)(half >> 10) & 31;
		ulong fraction = half & 0x3FF;
		int fractionBits = typeof( L ) == typeof( LaneS ) ? 23 : 52;
		int bias = typeof( L ) == typeof( LaneS ) ? 127 : 1023;
		if ( exponent == 31 && (t.Fpcr & 1u << 26) == 0 )
		{
			ulong infinity = sign | (typeof( L ) == typeof( LaneS ) ? 0x7F800000UL : 0x7FF0000000000000UL);
			return fraction == 0 ? infinity : Quieted<L>( t, infinity | fraction << (fractionBits - 10) );
		}

		if ( exponent == 0 )
		{
			if ( fraction == 0 ) return sign;
			int shift = BitOperations.LeadingZeroCount( (uint)fraction ) - 21;
			fraction = fraction << shift & 0x3FF;
			exponent = 1 - shift;
		}

		return sign | (ulong)(exponent - 15 + bias) << fractionBits | fraction << (fractionBits - 10);
	}

	public static ulong ToHalf<L>( ArmThread t, ulong value ) where L : struct, ILane
	{
		value = Flush<L>( t, value );
		int fractionBits = typeof( L ) == typeof( LaneS ) ? 23 : 52;
		int bias = typeof( L ) == typeof( LaneS ) ? 127 : 1023;
		ulong sign = value >> (L.Bits - 1) << 15;
		int exponent = (int)(value >> fractionBits) & (bias * 2 + 1);
		ulong fraction = value & (1UL << fractionBits) - 1;
		bool alternative = (t.Fpcr & 1u << 26) != 0;
		if ( exponent == bias * 2 + 1 )
		{
			if ( fraction == 0 ) return alternative ? sign | 0x7FFF : sign | 0x7C00;
			if ( alternative ) return sign;
			return (t.Fpcr & DefaultNanMode) != 0 ? 0x7E00 : sign | 0x7E00 | fraction >> (fractionBits - 10);
		}

		if ( exponent == 0 && fraction == 0 ) return sign;
		int target = exponent - bias + 15;
		ulong mantissa = exponent == 0 ? fraction : fraction | 1UL << fractionBits;
		int drop = fractionBits - 10;
		if ( target <= 0 )
		{
			drop += 1 - target;
			target = 0;
		}

		ulong kept = drop > 63 ? 0 : mantissa >> drop;
		ulong lost = drop > 63 ? mantissa : mantissa & (1UL << drop) - 1;
		ulong middle = drop > 63 ? ulong.MaxValue : 1UL << (drop - 1);
		bool up = Current( t ) switch
		{
			Rounding.Even => lost > middle || lost == middle && (kept & 1) != 0,
			Rounding.Up => lost != 0 && sign == 0,
			Rounding.Down => lost != 0 && sign != 0,
			_ => false,
		};
		ulong result = (target == 0 ? 0 : (ulong)(target - 1) << 10) + kept + (up ? 1UL : 0);
		if ( alternative )
			return result >= 0x8000 ? sign | 0x7FFF : sign | result;
		if ( result < 0x7C00 )
			return sign | result;
		bool toInfinity = Current( t ) switch
		{
			Rounding.Even => true,
			Rounding.Up => sign == 0,
			Rounding.Down => sign != 0,
			_ => false,
		};
		return sign | (toInfinity ? 0x7C00UL : 0x7BFFUL);
	}

	public static ulong ToSingle( ArmThread t, ulong value )
	{
		double exact = F64( value );
		if ( double.IsNaN( exact ) )
			return (t.Fpcr & DefaultNanMode) != 0 ? DefaultNan32 : (value >> 63) << 31 | 0x7FC00000 | value >> 29 & 0x3FFFFF;
		return Math.Abs( exact ) < F32( SmallestSingle ) && (t.Fpcr & FlushMode) != 0 ? value >> 63 << 31 : Bits( (float)exact );
	}

	public static ulong ToDouble( ArmThread t, ulong value ) => float.IsNaN( F32( value ) )
		? (t.Fpcr & DefaultNanMode) != 0 ? DefaultNan64 : (value >> 31 & 1) << 63 | DefaultNan64 | (value & 0x3FFFFF) << 29
		: Bits( (double)F32( Flush<LaneS>( t, value ) ) );

	public static ulong ToSingleOdd( ArmThread t, ulong value )
	{
		double exact = F64( Flush<LaneD>( t, value ) );
		if ( double.IsNaN( exact ) || double.IsInfinity( exact ) || exact == 0 ) return ToSingle( t, value );
		float near = (float)exact;
		uint bits = BitConverter.SingleToUInt32Bits( near );
		if ( near == exact ) return bits;
		if ( Math.Abs( (double)near ) > Math.Abs( exact ) || float.IsInfinity( near ) ) bits--;
		return Flush<LaneS>( t, bits | 1 );
	}

	private static int EstimateReciprocal( int scaled )
	{
		int value = scaled * 2 + 1;
		return ((1 << 19) / value + 1) / 2;
	}

	private static int FindRoot( int scaled )
	{
		int value = scaled < 256 ? scaled * 2 + 1 : ((scaled >> 1 << 1) + 1) * 2;
		int root = 512;
		while ( value * (root + 1) * (root + 1) < 1 << 28 )
			root++;
		return (root + 1) / 2;
	}

	public static uint UnsignedReciprocal( uint value ) => value < 1u << 31 ? uint.MaxValue : (uint)EstimateReciprocal( (int)(value >> 23) ) << 23;

	public static uint UnsignedRoot( uint value ) => value < 1u << 30 ? uint.MaxValue : (uint)_roots[(int)(value >> 23)] << 23;

	public static ulong Reciprocal<L>( ArmThread t, ulong value ) where L : struct, ILane
	{
		value = Flush<L>( t, value );
		int fractionBits = typeof( L ) == typeof( LaneS ) ? 23 : 52;
		int bias = typeof( L ) == typeof( LaneS ) ? 127 : 1023;
		ulong sign = value & Sign<L>();
		if ( IsNan<L>( value ) ) return Quieted<L>( t, value );
		int exponent = (int)(value >> fractionBits) & (bias * 2 + 1);
		ulong fraction = (value & (1UL << fractionBits) - 1) << (52 - fractionBits);
		if ( exponent == bias * 2 + 1 ) return sign;
		if ( exponent == 0 && fraction == 0 ) return sign | (ulong)(bias * 2 + 1) << fractionBits;
		if ( exponent == 0 && fraction >> 50 == 0 )
		{
			bool toInfinity = Current( t ) switch { Rounding.Even => true, Rounding.Up => sign == 0, Rounding.Down => sign != 0, _ => false };
			ulong infinity = (ulong)(bias * 2 + 1) << fractionBits;
			return sign | (toInfinity ? infinity : infinity - 1);
		}

		if ( exponent == 0 )
		{
			if ( (fraction >> 51 & 1) == 0 )
			{
				exponent = -1;
				fraction = fraction << 2 & (1UL << 52) - 1;
			}
			else
			{
				fraction = fraction << 1 & (1UL << 52) - 1;
			}
		}

		int estimate = EstimateReciprocal( 256 | (int)(fraction >> 44) );
		int resultExponent = bias * 2 - 1 - exponent;
		ulong resultFraction = (ulong)(estimate & 255) << 44;
		if ( resultExponent == 0 )
		{
			resultFraction = 1UL << 51 | resultFraction >> 1;
		}
		else if ( resultExponent == -1 )
		{
			resultFraction = 1UL << 50 | resultFraction >> 2;
			resultExponent = 0;
		}

		return Flush<L>( t, sign | (ulong)resultExponent << fractionBits | resultFraction >> (52 - fractionBits) );
	}

	public static ulong Root<L>( ArmThread t, ulong value ) where L : struct, ILane
	{
		value = Flush<L>( t, value );
		int fractionBits = typeof( L ) == typeof( LaneS ) ? 23 : 52;
		int bias = typeof( L ) == typeof( LaneS ) ? 127 : 1023;
		ulong sign = value & Sign<L>();
		if ( IsNan<L>( value ) ) return Quieted<L>( t, value );
		int exponent = (int)(value >> fractionBits) & (bias * 2 + 1);
		ulong fraction = (value & (1UL << fractionBits) - 1) << (52 - fractionBits);
		if ( exponent == 0 && fraction == 0 ) return sign | (ulong)(bias * 2 + 1) << fractionBits;
		if ( sign != 0 ) return DefaultNan<L>();
		if ( exponent == bias * 2 + 1 ) return 0;
		if ( exponent == 0 )
		{
			while ( (fraction >> 51 & 1) == 0 )
			{
				fraction <<= 1;
				exponent--;
			}
			fraction = fraction << 1 & (1UL << 52) - 1;
		}

		int scaled = (exponent & 1) == 0 ? 256 | (int)(fraction >> 44) : 128 | (int)(fraction >> 45);
		int estimate = _roots[scaled];
		int resultExponent = (bias * 3 - 1 - exponent) / 2;
		return (ulong)resultExponent << fractionBits | (ulong)(estimate & 255) << (fractionBits - 8);
	}

	public static void Compare<L>( ArmThread t, ulong a, ulong b ) where L : struct, ILane
	{
		a = Flush<L>( t, a );
		b = Flush<L>( t, b );
		bool less = Less<L>( a, b );
		bool same = Same<L>( a, b );
		bool ordered = less || same || Less<L>( b, a );
		t.N = less;
		t.Z = same;
		t.C = !less;
		t.O = !ordered;
	}
}

public enum Rounding
{
	Even,
	Up,
	Down,
	Zero,
	Away,
	Current,
}

public interface IScalarFloat : IElement
{
	static abstract float Of( float a, float b );
	static abstract double Of( double a, double b );
}

public struct ScalarFloat<F, L, D, N, M> : IOp where F : struct, IScalarFloat where L : struct, ILane where D : struct, IIndex where N : struct, IIndex where M : struct, IIndex
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		if ( typeof( L ) == typeof( LaneS ) )
		{
			float a = N.Single( v, ref i );
			float b = M.Single( v, ref i );
			float result = F.Of( a, b );
			if ( !Fp.NeedsExact<F, L>( Fp.Bits( result ), Fp.Bits( a ), Fp.Bits( b ) ) )
				v[D.Of( ref i ) * 2] = Fp.Bits( result );
			else
				Fp.Exact<F, L>( t, v, D.Of( ref i ) | N.Of( ref i ) << 8 | M.Of( ref i ) << 16 );
		}
		else
		{
			double a = Fp.F64( v[N.Of( ref i ) * 2] );
			double b = Fp.F64( v[M.Of( ref i ) * 2] );
			double result = F.Of( a, b );
			if ( !Fp.NeedsExact<F, L>( Fp.Bits( result ), Fp.Bits( a ), Fp.Bits( b ) ) )
				v[D.Of( ref i ) * 2] = Fp.Bits( result );
			else
				Fp.Exact<F, L>( t, v, D.Of( ref i ) | N.Of( ref i ) << 8 | M.Of( ref i ) << 16 );
		}

		v[D.Of( ref i ) * 2 + 1] = 0;
	}
}

public struct SingleFloat<F, D, N, M> : IOp where F : struct, IScalarFloat where D : struct, IIndex where N : struct, IIndex where M : struct, IIndex
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		float a = N.Single( v, ref i );
		float b = M.Single( v, ref i );
		float result = F.Of( a, b );
		if ( Fp.NeedsExact<F, LaneS>( Fp.Bits( result ), Fp.Bits( a ), Fp.Bits( b ) ) )
			result = Fp.Exact<F>( t, a, b );
		D.SetSingle( v, ref i, result );
	}
}

public struct SingleMulAdd<P, G, D, N, M, A> : IOp
	where P : struct, ISwitch where G : struct, ISwitch where D : struct, IIndex where N : struct, IIndex where M : struct, IIndex where A : struct, IIndex
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		float a = N.Single( v, ref i );
		float b = M.Single( v, ref i );
		float addend = A.Single( v, ref i );
		float result = MathF.FusedMultiplyAdd( typeof( P ) == typeof( Yes ) ? -a : a, b, typeof( G ) == typeof( Yes ) ? -addend : addend );
		if ( float.IsNaN( result ) )
			result = Fp.Exact<P, G>( t, a, b, addend );
		D.SetSingle( v, ref i, result );
	}
}

public struct CopySingle<D, N> : IOp where D : struct, IIndex where N : struct, IIndex
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i ) => D.SetSingle( v, ref i, N.Single( v, ref i ) );
}

public struct FloatAdd : IFloatElement, IScalarFloat
{
	[MethodImpl( AggressiveInlining )] public static float Of( float a, float b ) => a + b;

	[MethodImpl( AggressiveInlining )] public static double Of( double a, double b ) => a + b;

	[MethodImpl( AggressiveInlining )]
	public static ulong Compute<L>( ulong d, ulong a, ulong b ) where L : struct, ILane
		=> typeof( L ) == typeof( LaneS ) ? Fp.Bits( Fp.F32( a ) + Fp.F32( b ) ) : Fp.Bits( Fp.F64( a ) + Fp.F64( b ) );

	[MethodImpl( AggressiveInlining )]
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane => Fp.Compute<FloatAdd, L>( t, a, b );
}

public struct FloatSub : IFloatElement, IScalarFloat
{
	[MethodImpl( AggressiveInlining )] public static float Of( float a, float b ) => a - b;

	[MethodImpl( AggressiveInlining )] public static double Of( double a, double b ) => a - b;

	[MethodImpl( AggressiveInlining )]
	public static ulong Compute<L>( ulong d, ulong a, ulong b ) where L : struct, ILane
		=> typeof( L ) == typeof( LaneS ) ? Fp.Bits( Fp.F32( a ) - Fp.F32( b ) ) : Fp.Bits( Fp.F64( a ) - Fp.F64( b ) );

	[MethodImpl( AggressiveInlining )]
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane => Fp.Compute<FloatSub, L>( t, a, b );
}

public struct FloatMul : IFloatElement, IScalarFloat
{
	[MethodImpl( AggressiveInlining )] public static float Of( float a, float b ) => a * b;

	[MethodImpl( AggressiveInlining )] public static double Of( double a, double b ) => a * b;

	[MethodImpl( AggressiveInlining )]
	public static ulong Compute<L>( ulong d, ulong a, ulong b ) where L : struct, ILane
		=> typeof( L ) == typeof( LaneS ) ? Fp.Bits( Fp.F32( a ) * Fp.F32( b ) ) : Fp.Bits( Fp.F64( a ) * Fp.F64( b ) );

	[MethodImpl( AggressiveInlining )]
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane => Fp.Compute<FloatMul, L>( t, a, b );
}

public struct FloatMulNeg : IScalarFloat
{
	[MethodImpl( AggressiveInlining )] public static float Of( float a, float b ) => -(a * b);

	[MethodImpl( AggressiveInlining )] public static double Of( double a, double b ) => -(a * b);

	[MethodImpl( AggressiveInlining )]
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane => FloatMul.Apply<L>( t, d, a, b ) ^ Fp.Sign<L>();
}

public struct FloatMulExtended : IElement
{
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
	{
		a = Fp.Flush<L>( t, a );
		b = Fp.Flush<L>( t, b );
		ulong product = typeof( L ) == typeof( LaneS ) ? Fp.Bits( Fp.F32( a ) * Fp.F32( b ) ) : Fp.Bits( Fp.F64( a ) * Fp.F64( b ) );
		if ( !Fp.IsNan<L>( product ) ) return Fp.Flush<L>( t, product );
		if ( Fp.IsNan<L>( a ) || Fp.IsNan<L>( b ) ) return Fp.PickNan<L>( t, a, b );
		return (a ^ b) & Fp.Sign<L>() | (typeof( L ) == typeof( LaneS ) ? 0x40000000UL : 0x4000000000000000UL);
	}
}

public struct FloatDiv : IFloatElement, IScalarFloat
{
	static bool IElement.IsSensitive { [MethodImpl( AggressiveInlining )] get => true; }

	[MethodImpl( AggressiveInlining )] public static float Of( float a, float b ) => a / b;

	[MethodImpl( AggressiveInlining )] public static double Of( double a, double b ) => a / b;

	[MethodImpl( AggressiveInlining )]
	public static ulong Compute<L>( ulong d, ulong a, ulong b ) where L : struct, ILane
		=> typeof( L ) == typeof( LaneS ) ? Fp.Bits( Fp.F32( a ) / Fp.F32( b ) ) : Fp.Bits( Fp.F64( a ) / Fp.F64( b ) );

	[MethodImpl( AggressiveInlining )]
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane => Fp.Compute<FloatDiv, L>( t, a, b );
}

public struct FloatMulAdd<G> : IFloatElement where G : struct, ISwitch
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Compute<L>( ulong d, ulong a, ulong b ) where L : struct, ILane => Fp.Fused<L>( d, typeof( G ) == typeof( Yes ) ? a ^ Fp.Sign<L>() : a, b );

	[MethodImpl( AggressiveInlining )]
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane => Fp.MulAdd<L>( t, d, typeof( G ) == typeof( Yes ) ? a ^ Fp.Sign<L>() : a, b );
}

public struct FloatDifference : IElement
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane => FloatSub.Apply<L>( t, d, a, b ) & ~Fp.Sign<L>() & L.Mask;
}

public struct FloatMax<G, C> : IElement where G : struct, ISwitch where C : struct, ISwitch
{
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
	{
		a = Fp.Flush<L>( t, a );
		b = Fp.Flush<L>( t, b );
		if ( Fp.IsNan<L>( a ) || Fp.IsNan<L>( b ) )
		{
			if ( typeof( C ) == typeof( Yes ) && !Fp.IsSignaling<L>( a ) && !Fp.IsSignaling<L>( b ) )
			{
				if ( !Fp.IsNan<L>( a ) ) return a;
				if ( !Fp.IsNan<L>( b ) ) return b;
			}
			return Fp.PickNan<L>( t, a, b );
		}

		if ( Fp.Same<L>( a, b ) ) return typeof( G ) == typeof( Yes ) ? a & b : a | b;
		return Fp.Less<L>( a, b ) == (typeof( G ) == typeof( Yes )) ? b : a;
	}
}

public enum FloatTest
{
	Equal,
	AtLeast,
	Greater,
	AtMost,
	Less,
}

public struct FloatCompare<K, G> : IElement where K : struct, IConst where G : struct, ISwitch
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
	{
		a = Fp.Flush<L>( t, a );
		b = Fp.Flush<L>( t, b );
		if ( typeof( G ) == typeof( Yes ) )
		{
			a &= ~Fp.Sign<L>();
			b &= ~Fp.Sign<L>();
		}

		return Packed.All( (FloatTest)K.Value switch
		{
			FloatTest.Equal => Fp.Same<L>( a, b ),
			FloatTest.AtLeast => Fp.AtMost<L>( b, a ),
			FloatTest.Greater => Fp.Less<L>( b, a ),
			FloatTest.AtMost => Fp.AtMost<L>( a, b ),
			_ => Fp.Less<L>( a, b ),
		} );
	}
}

public struct FloatReciprocalStep : IElement
{
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
	{
		a = Fp.Flush<L>( t, a );
		b = Fp.Flush<L>( t, b );
		ulong negated = a ^ Fp.Sign<L>();
		ulong result = typeof( L ) == typeof( LaneS )
			? Fp.Bits( MathF.FusedMultiplyAdd( Fp.F32( negated ), Fp.F32( b ), 2f ) )
			: Fp.Bits( Math.FusedMultiplyAdd( Fp.F64( negated ), Fp.F64( b ), 2.0 ) );
		if ( !Fp.IsNan<L>( result ) ) return result;
		if ( Fp.IsNan<L>( a ) || Fp.IsNan<L>( b ) ) return Fp.PickNan<L>( t, negated, b );
		return typeof( L ) == typeof( LaneS ) ? 0x40000000UL : 0x4000000000000000UL;
	}
}

public struct FloatRootStep : IElement
{
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
	{
		a = Fp.Flush<L>( t, a );
		b = Fp.Flush<L>( t, b );
		ulong negated = a ^ Fp.Sign<L>();
		if ( Fp.IsNan<L>( a ) || Fp.IsNan<L>( b ) ) return Fp.PickNan<L>( t, negated, b );
		ulong product = typeof( L ) == typeof( LaneS ) ? Fp.Bits( Fp.F32( a ) * Fp.F32( b ) ) : Fp.Bits( Fp.F64( a ) * Fp.F64( b ) );
		if ( Fp.IsNan<L>( product ) ) return typeof( L ) == typeof( LaneS ) ? 0x3FC00000UL : 0x3FF8000000000000UL;
		return typeof( L ) == typeof( LaneS )
			? Fp.Bits( Halve( Fp.F32( negated ), Fp.F32( b ) ) )
			: Fp.Bits( Halve( Fp.F64( negated ), Fp.F64( b ) ) );
	}

	private static float Halve( float a, float b )
	{
		float twice = MathF.FusedMultiplyAdd( a, b, 3f );
		return float.IsInfinity( twice ) && float.IsFinite( b ) ? MathF.FusedMultiplyAdd( a * 0.5f, b, 1.5f ) : twice * 0.5f;
	}

	private static double Halve( double a, double b )
	{
		double twice = Math.FusedMultiplyAdd( a, b, 3.0 );
		return double.IsInfinity( twice ) && double.IsFinite( b ) ? Math.FusedMultiplyAdd( a * 0.5, b, 1.5 ) : twice * 0.5;
	}
}

public struct FloatAbs : IWordElement
{
	[MethodImpl( AggressiveInlining )] public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane => a & ~Fp.Sign<L>();
	[MethodImpl( AggressiveInlining )] public static ulong ApplyWord<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane => a & ~Packed.Tops<L>();
}

public struct FloatNeg : IWordElement
{
	[MethodImpl( AggressiveInlining )] public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane => a ^ Fp.Sign<L>();
	[MethodImpl( AggressiveInlining )] public static ulong ApplyWord<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane => a ^ Packed.Tops<L>();
}

public struct FloatCopy : IElement
{
	[MethodImpl( AggressiveInlining )] public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane => a;
}

public struct FloatRoot : IScalarFloat
{
	static bool IElement.IsSensitive { [MethodImpl( AggressiveInlining )] get => true; }

	[MethodImpl( AggressiveInlining )] public static float Of( float a, float b ) => MathF.Sqrt( a );

	[MethodImpl( AggressiveInlining )] public static double Of( double a, double b ) => Math.Sqrt( a );

	[MethodImpl( AggressiveInlining )]
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
	{
		a = Fp.Flush<L>( t, a );
		return Fp.Checked<L>( t, typeof( L ) == typeof( LaneS ) ? Fp.Bits( MathF.Sqrt( Fp.F32( a ) ) ) : Fp.Bits( Math.Sqrt( Fp.F64( a ) ) ), a, a );
	}
}

public struct FloatRound<K> : IElement where K : struct, IConst
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
	{
		Rounding mode = (Rounding)K.Value;
		if ( mode == Rounding.Current ) mode = Fp.Current( t );
		a = Fp.Flush<L>( t, a );
		return Fp.Checked<L>( t, typeof( L ) == typeof( LaneS ) ? Fp.Bits( (float)Fp.Round( Fp.F32( a ), mode ) ) : Fp.Bits( Fp.Round( Fp.F64( a ), mode ) ), a, a );
	}
}

public struct FloatReciprocal : IElement
{
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane => Fp.Reciprocal<L>( t, a );
}

public struct FloatReciprocalRoot : IElement
{
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane => Fp.Root<L>( t, a );
}

public struct FloatReciprocalExponent : IElement
{
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
	{
		if ( Fp.IsNan<L>( a ) ) return Fp.PickNan<L>( t, a, a );
		int fractionBits = typeof( L ) == typeof( LaneS ) ? 23 : 52;
		ulong mask = typeof( L ) == typeof( LaneS ) ? 0xFFUL : 0x7FFUL;
		ulong exponent = a >> fractionBits & mask;
		return a & Fp.Sign<L>() | (exponent == 0 ? mask - 1 : ~exponent & mask) << fractionBits;
	}
}

public struct UnsignedReciprocal : IElement
{
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane => Fp.UnsignedReciprocal( (uint)a );
}

public struct UnsignedReciprocalRoot : IElement
{
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane => Fp.UnsignedRoot( (uint)a );
}

public struct FloatToInteger<K, G> : IElement where K : struct, IConst where G : struct, ISwitch
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
	{
		Rounding mode = (Rounding)K.Value;
		if ( mode == Rounding.Current ) mode = Fp.Current( t );
		a = Fp.Flush<L>( t, a );
		double value = typeof( L ) == typeof( LaneS ) ? Fp.F32( a ) : Fp.F64( a );
		if ( b != 0 ) value *= BitConverter.UInt64BitsToDouble( (1023 + b) << 52 );
		value = Fp.Round( value, mode );
		return typeof( L ) == typeof( LaneS ) ? Fp.ToInteger<W>( value, typeof( G ) == typeof( Yes ) ) : Fp.ToInteger<X>( value, typeof( G ) == typeof( Yes ) );
	}
}

public static class IntegerFloat
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Convert<L>( ulong value, bool signed, int fraction ) where L : struct, ILane
	{
		if ( typeof( L ) == typeof( LaneS ) )
		{
			float single = signed ? (long)value : value;
			return Fp.Bits( fraction == 0 ? single : single * BitConverter.UInt32BitsToSingle( (uint)(127 - fraction) << 23 ) );
		}

		double result = signed ? (long)value : value;
		return Fp.Bits( fraction == 0 ? result : result * BitConverter.UInt64BitsToDouble( (ulong)(1023 - fraction) << 52 ) );
	}
}

public struct IntegerToFloat<G> : IElement where G : struct, ISwitch
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Apply<L>( ArmThread t, ulong d, ulong a, ulong b ) where L : struct, ILane
		=> IntegerFloat.Convert<L>( Lane.Extend<G, L>( a ), typeof( G ) == typeof( Yes ), (int)b );
}

public struct RegisterToFloat<G, S, L, D, N, K> : IOp
	where G : struct, ISwitch where S : struct, ISize where L : struct, ILane where D : struct, IIndex where N : struct, IIndex where K : struct, INumber
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		ulong value = Reg.Trim<S>( N.Read( x, ref i ) );
		if ( typeof( G ) == typeof( Yes ) && typeof( S ) != typeof( X ) ) value = (ulong)(int)value;
		D.SetBits( v, ref i, IntegerFloat.Convert<L>( value, typeof( G ) == typeof( Yes ), (int)K.Of( ref i ) ) );
	}
}

public struct FloatToRegister<R, G, S, L, D, N, K> : IOp
	where R : struct, IConst where G : struct, ISwitch where S : struct, ISize where L : struct, ILane where D : struct, IIndex where N : struct, IIndex
	where K : struct, INumber
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		ulong bits = Fp.Flush<L>( t, N.Bits<L>( v, ref i ) );
		double value = typeof( L ) == typeof( LaneS ) ? Fp.F32( bits ) : Fp.F64( bits );
		ulong fraction = K.Of( ref i );
		if ( fraction != 0 ) value *= BitConverter.UInt64BitsToDouble( (1023 + fraction) << 52 );
		D.Write( x, ref i, Reg.Trim<S>( Fp.ToInteger<S>( Fp.Round( value, (Rounding)R.Value ), typeof( G ) == typeof( Yes ) ) ) );
	}
}

public struct MoveFromVector<S, D, N, K> : IOp where S : struct, ISize where D : struct, IIndex where N : struct, IIndex where K : struct, IConst
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
		=> D.Write( x, ref i, Reg.Trim<S>( N.IsHeld ? N.Bits<LaneD>( v, ref i ) : v[N.Of( ref i ) * 2 + (int)K.Value] ) );
}

public struct MoveToVector<S, D, N> : IOp where S : struct, ISize where D : struct, IIndex where N : struct, IIndex
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i ) => D.SetBits( v, ref i, Reg.Trim<S>( N.Read( x, ref i ) ) );
}

public struct MoveToVectorTop<D, N> : IOp where D : struct, IIndex where N : struct, IIndex
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i ) => v[D.Of( ref i ) * 2 + 1] = N.Read( x, ref i );
}

public struct FloatMulAdd4<P, G, L, D, N, M, A> : IOp
	where P : struct, ISwitch where G : struct, ISwitch where L : struct, ILane where D : struct, IIndex where N : struct, IIndex where M : struct, IIndex
	where A : struct, IIndex
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		if ( typeof( L ) == typeof( LaneS ) )
		{
			float a = N.Single( v, ref i );
			float b = M.Single( v, ref i );
			float addend = A.Single( v, ref i );
			float result = MathF.FusedMultiplyAdd( typeof( P ) == typeof( Yes ) ? -a : a, b, typeof( G ) == typeof( Yes ) ? -addend : addend );
			if ( !float.IsNaN( result ) )
				v[D.Of( ref i ) * 2] = Fp.Bits( result );
			else
				Fp.Exact<P, G, L>( t, v, D.Of( ref i ) | N.Of( ref i ) << 8 | M.Of( ref i ) << 16 | A.Of( ref i ) << 24 );
		}
		else
		{
			double a = Fp.F64( v[N.Of( ref i ) * 2] );
			double b = Fp.F64( v[M.Of( ref i ) * 2] );
			double addend = Fp.F64( v[A.Of( ref i ) * 2] );
			double result = Math.FusedMultiplyAdd( typeof( P ) == typeof( Yes ) ? -a : a, b, typeof( G ) == typeof( Yes ) ? -addend : addend );
			if ( !double.IsNaN( result ) )
				v[D.Of( ref i ) * 2] = Fp.Bits( result );
			else
				Fp.Exact<P, G, L>( t, v, D.Of( ref i ) | N.Of( ref i ) << 8 | M.Of( ref i ) << 16 | A.Of( ref i ) << 24 );
		}

		v[D.Of( ref i ) * 2 + 1] = 0;
	}
}

public struct FloatTestFlags<L, N, B> : IOp where L : struct, ILane where N : struct, IIndex where B : struct, ISource
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i ) => Fp.Compare<L>( t, N.Bits<L>( v, ref i ), B.Lane<L>( v, 0, ref i ) );
}

public struct FloatTestIf<L, Q, N, M, K> : IOp where L : struct, ILane where Q : struct, ICondition where N : struct, IIndex where M : struct, IIndex where K : struct, INumber
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		if ( Q.Holds( t, x, v, ref i ) )
			Fp.Compare<L>( t, N.Bits<L>( v, ref i ), M.Bits<L>( v, ref i ) );
		else
			t.Nzcv = (uint)K.Of( ref i ) << 28;
	}
}

public struct FloatSelect<L, Q, D, N, M> : IOp where L : struct, ILane where Q : struct, ICondition where D : struct, IIndex where N : struct, IIndex where M : struct, IIndex
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i ) => D.SetBits( v, ref i, Q.Holds( t, x, v, ref i ) ? N.Bits<L>( v, ref i ) : M.Bits<L>( v, ref i ) );
}

public enum FloatFormat
{
	SingleToDouble,
	DoubleToSingle,
	HalfToSingle,
	HalfToDouble,
	SingleToHalf,
	DoubleToHalf,
	DoubleToSingleOdd,
}

public static class FloatConvert
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Apply( FloatFormat format, ArmThread t, ulong value ) => format switch
	{
		FloatFormat.SingleToDouble => Fp.ToDouble( t, (uint)value ),
		FloatFormat.DoubleToSingle => Fp.ToSingle( t, value ),
		FloatFormat.HalfToSingle => Fp.FromHalf<LaneS>( t, (ushort)value ),
		FloatFormat.HalfToDouble => Fp.FromHalf<LaneD>( t, (ushort)value ),
		FloatFormat.SingleToHalf => Fp.ToHalf<LaneS>( t, (uint)value ),
		FloatFormat.DoubleToHalf => Fp.ToHalf<LaneD>( t, value ),
		_ => Fp.ToSingleOdd( t, value ),
	};
}

public struct ConvertScalar<K, D, N> : IOp where K : struct, IConst where D : struct, IIndex where N : struct, IIndex
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i ) => Vector.Set( v, D.Of( ref i ), FloatConvert.Apply( (FloatFormat)K.Value, t, v[N.Of( ref i ) * 2] ), 0 );
}

public struct ConvertLonger<K, L, U, D, N> : IShared where K : struct, IConst where L : struct, ILane where U : struct, ISwitch where D : struct, IIndex where N : struct, IIndex
{
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		ulong source = v[N.Of( ref i ) * 2 + (typeof( U ) == typeof( Yes ) ? 1 : 0)];
		FloatFormat format = (FloatFormat)K.Value;
		if ( typeof( L ) == typeof( LaneS ) )
		{
			Vector.Set( v, D.Of( ref i ), FloatConvert.Apply( format, t, source ), FloatConvert.Apply( format, t, source >> 32 ) );
			return;
		}

		ulong low = FloatConvert.Apply( format, t, source ) | FloatConvert.Apply( format, t, source >> 16 ) << 32;
		ulong high = FloatConvert.Apply( format, t, source >> 32 ) | FloatConvert.Apply( format, t, source >> 48 ) << 32;
		Vector.Set( v, D.Of( ref i ), low, high );
	}
}

public struct ConvertNarrower<K, L, U, D, N> : IShared where K : struct, IConst where L : struct, ILane where U : struct, ISwitch where D : struct, IIndex where N : struct, IIndex
{
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		int n = N.Of( ref i ) * 2;
		FloatFormat format = (FloatFormat)K.Value;
		ulong result = typeof( L ) == typeof( LaneS )
			? FloatConvert.Apply( format, t, v[n] ) | FloatConvert.Apply( format, t, v[n + 1] ) << 32
			: FloatConvert.Apply( format, t, v[n] ) | FloatConvert.Apply( format, t, v[n] >> 32 ) << 16
				| FloatConvert.Apply( format, t, v[n + 1] ) << 32 | FloatConvert.Apply( format, t, v[n + 1] >> 32 ) << 48;
		Vector.SetPart<U>( v, D.Of( ref i ), result );
	}
}
