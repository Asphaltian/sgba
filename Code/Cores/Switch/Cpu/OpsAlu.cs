using System.Numerics;
using System.Runtime.CompilerServices;
using static System.Runtime.CompilerServices.MethodImplOptions;

namespace Emulotl.Switch;

public interface IValue
{
	static abstract ulong Get( ulong[] x, ref Frame i );
}

public struct RegValue<M> : IValue where M : struct, IIndex
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Get( ulong[] x, ref Frame i ) => M.Read( x, ref i );
}

public struct ImmValue<K> : IValue where K : struct, INumber
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Get( ulong[] x, ref Frame i ) => K.Of( ref i );
}

public struct NearValue<C> : IValue where C : struct
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Get( ulong[] x, ref Frame i ) => (ulong)(Unsafe.SizeOf<C>() - 1);
}

public struct NotValue<T> : IValue where T : struct, IValue
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Get( ulong[] x, ref Frame i ) => ~T.Get( x, ref i );
}

public struct ShiftedValue<S, F, M, K> : IValue where S : struct, ISize where F : struct, IShift where M : struct, IIndex where K : struct, INumber
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Get( ulong[] x, ref Frame i ) => F.Apply<S>( Reg.Trim<S>( M.Read( x, ref i ) ), (int)K.Of( ref i ) );
}

public struct ExtendedValue<E, M, K> : IValue where E : struct, IExtend where M : struct, IIndex where K : struct, INumber
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Get( ulong[] x, ref Frame i ) => E.Apply( M.Read( x, ref i ) ) << (int)K.Of( ref i );
}

public interface IShift
{
	static abstract ulong Apply<S>( ulong value, int amount ) where S : struct, ISize;
}

public struct Lsl : IShift
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Apply<S>( ulong value, int amount ) where S : struct, ISize => typeof( S ) == typeof( X ) ? value << amount : (uint)value << amount;
}

public struct Lsr : IShift
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Apply<S>( ulong value, int amount ) where S : struct, ISize => typeof( S ) == typeof( X ) ? value >> amount : (uint)value >> amount;
}

public struct Asr : IShift
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Apply<S>( ulong value, int amount ) where S : struct, ISize => typeof( S ) == typeof( X ) ? (ulong)((long)value >> amount) : (uint)((int)value >> amount);
}

public struct Ror : IShift
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Apply<S>( ulong value, int amount ) where S : struct, ISize
		=> typeof( S ) == typeof( X ) ? BitOperations.RotateRight( value, amount ) : BitOperations.RotateRight( (uint)value, amount );
}

public interface IExtend
{
	static abstract ulong Apply( ulong value );
}

public struct Uxtb : IExtend { [MethodImpl( AggressiveInlining )] public static ulong Apply( ulong value ) => (byte)value; }
public struct Uxth : IExtend { [MethodImpl( AggressiveInlining )] public static ulong Apply( ulong value ) => (ushort)value; }
public struct Uxtw : IExtend { [MethodImpl( AggressiveInlining )] public static ulong Apply( ulong value ) => (uint)value; }
public struct Uxtx : IExtend { [MethodImpl( AggressiveInlining )] public static ulong Apply( ulong value ) => value; }
public struct Sxtb : IExtend { [MethodImpl( AggressiveInlining )] public static ulong Apply( ulong value ) => (ulong)(sbyte)value; }
public struct Sxth : IExtend { [MethodImpl( AggressiveInlining )] public static ulong Apply( ulong value ) => (ulong)(short)value; }
public struct Sxtw : IExtend { [MethodImpl( AggressiveInlining )] public static ulong Apply( ulong value ) => (ulong)(int)value; }

public static class Alu
{
	[MethodImpl( AggressiveInlining )]
	public static ulong AddWithCarry<S>( ArmThread t, ulong a, ulong b, bool carry ) where S : struct, ISize
	{
		if ( typeof( S ) == typeof( X ) )
		{
			ulong partial = a + b;
			ulong sum = partial + (carry ? 1UL : 0);
			t.N = (long)sum < 0;
			t.Z = sum == 0;
			t.C = partial < a || sum < partial;
			t.O = (long)((a ^ sum) & (b ^ sum)) < 0;
			return sum;
		}

		ulong wide = (ulong)(uint)a + (uint)b + (carry ? 1UL : 0);
		uint result = (uint)wide;
		t.N = (int)result < 0;
		t.Z = result == 0;
		t.C = wide >> 32 != 0;
		t.O = (int)(((uint)a ^ result) & ((uint)b ^ result)) < 0;
		return result;
	}

	[MethodImpl( AggressiveInlining )]
	public static ulong Subtract<S>( ArmThread t, ulong a, ulong b ) where S : struct, ISize
	{
		if ( typeof( S ) == typeof( X ) )
		{
			ulong difference = a - b;
			t.N = (long)difference < 0;
			t.Z = a == b;
			t.C = a >= b;
			t.O = (long)((a ^ b) & (a ^ difference)) < 0;
			return difference;
		}

		uint result = (uint)a - (uint)b;
		t.N = (int)result < 0;
		t.Z = (uint)a == (uint)b;
		t.C = (uint)a >= (uint)b;
		t.O = (int)(((uint)a ^ (uint)b) & ((uint)a ^ result)) < 0;
		return result;
	}

	[MethodImpl( AggressiveInlining )]
	public static void Test<S>( ArmThread t, ulong value ) where S : struct, ISize
	{
		t.N = typeof( S ) == typeof( X ) ? (long)value < 0 : (int)value < 0;
		t.Z = typeof( S ) == typeof( X ) ? value == 0 : (uint)value == 0;
		t.C = false;
		t.O = false;
	}

	public static ulong Reverse( ulong value )
	{
		value = (value >> 1 & 0x5555555555555555) | (value & 0x5555555555555555) << 1;
		value = (value >> 2 & 0x3333333333333333) | (value & 0x3333333333333333) << 2;
		value = (value >> 4 & 0x0F0F0F0F0F0F0F0F) | (value & 0x0F0F0F0F0F0F0F0F) << 4;
		return System.Buffers.Binary.BinaryPrimitives.ReverseEndianness( value );
	}

	public static uint Crc32( uint crc, ulong value, int bytes, uint polynomial )
	{
		for ( int i = 0; i < bytes; i++ )
		{
			crc ^= (byte)(value >> (i * 8));
			for ( int bit = 0; bit < 8; bit++ )
				crc = (crc >> 1) ^ (polynomial & (uint)-(int)(crc & 1));
		}

		return crc;
	}
}

public struct Add<S, F, D, N, B> : IOp where S : struct, ISize where F : struct, ISwitch where D : struct, IIndex where N : struct, IIndex where B : struct, IValue
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		ulong a = N.Read( x, ref i );
		ulong b = B.Get( x, ref i );
		ulong sum = typeof( F ) == typeof( SetFlags ) ? Alu.AddWithCarry<S>( t, a, b, false ) : a + b;
		D.Write( x, ref i, typeof( S ) == typeof( X ) ? sum : (uint)sum );
	}
}

public struct Sub<S, F, D, N, B> : IOp where S : struct, ISize where F : struct, ISwitch where D : struct, IIndex where N : struct, IIndex where B : struct, IValue
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		ulong a = N.Read( x, ref i );
		ulong b = B.Get( x, ref i );
		ulong difference = typeof( F ) == typeof( SetFlags ) ? Alu.Subtract<S>( t, a, b ) : a - b;
		D.Write( x, ref i, typeof( S ) == typeof( X ) ? difference : (uint)difference );
	}
}

public struct AddCarry<S, F, D, N, B> : IOp where S : struct, ISize where F : struct, ISwitch where D : struct, IIndex where N : struct, IIndex where B : struct, IValue
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		ulong a = N.Read( x, ref i );
		ulong b = B.Get( x, ref i );
		D.Write( x, ref i, Reg.Trim<S>( typeof( F ) == typeof( SetFlags ) ? Alu.AddWithCarry<S>( t, a, b, t.C ) : a + b + (t.C ? 1UL : 0) ) );
	}
}

public interface ILogic
{
	static abstract ulong Apply( ulong a, ulong b );
}

public struct AndLogic : ILogic { [MethodImpl( AggressiveInlining )] public static ulong Apply( ulong a, ulong b ) => a & b; }
public struct OrrLogic : ILogic { [MethodImpl( AggressiveInlining )] public static ulong Apply( ulong a, ulong b ) => a | b; }
public struct EorLogic : ILogic { [MethodImpl( AggressiveInlining )] public static ulong Apply( ulong a, ulong b ) => a ^ b; }

public struct Logic<L, S, F, D, N, B> : IOp
	where L : struct, ILogic where S : struct, ISize where F : struct, ISwitch where D : struct, IIndex where N : struct, IIndex where B : struct, IValue
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		ulong result = L.Apply( N.Read( x, ref i ), B.Get( x, ref i ) );
		if ( typeof( F ) == typeof( SetFlags ) )
			Alu.Test<S>( t, result );
		D.Write( x, ref i, typeof( S ) == typeof( X ) ? result : (uint)result );
	}
}

public struct SetValue<S, D, B> : IOp where S : struct, ISize where D : struct, IIndex where B : struct, IValue
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		ulong value = B.Get( x, ref i );
		D.Write( x, ref i, typeof( S ) == typeof( X ) ? value : (uint)value );
	}
}

public struct CopyRegister<D, N> : IOp where D : struct, IIndex where N : struct, IIndex
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i ) => D.Write( x, ref i, N.Read( x, ref i ) );
}

public struct MoveKeep<S, D, K, P> : IOp where S : struct, ISize where D : struct, IIndex where K : struct, INumber where P : struct, INumber
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		int shift = (int)P.Of( ref i );
		D.Write( x, ref i, Reg.Trim<S>( D.Read( x, ref i ) & ~(0xFFFFUL << shift) | K.Of( ref i ) << shift ) );
	}
}

public struct BitfieldExtract<S, G, D, N, R, E> : IOp
	where S : struct, ISize where G : struct, ISwitch where D : struct, IIndex where N : struct, IIndex where R : struct, INumber where E : struct, INumber
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		int first = (int)R.Of( ref i );
		int last = (int)E.Of( ref i );
		ulong value = N.Read( x, ref i ) << (63 - last);
		int down = last >= first ? 63 - last + first : 63 - last;
		value = typeof( G ) == typeof( Yes ) ? (ulong)((long)value >> down) : value >> down;
		if ( last < first )
			value <<= (typeof( S ) == typeof( X ) ? 64 : 32) - first;
		D.Write( x, ref i, Reg.Trim<S>( value ) );
	}
}

public struct BitfieldInsert<S, D, N, R, K> : IOp where S : struct, ISize where D : struct, IIndex where N : struct, IIndex where R : struct, INumber where K : struct, INumber
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		ulong mask = K.Of( ref i );
		D.Write( x, ref i, Reg.Trim<S>( D.Read( x, ref i ) & ~mask | Ror.Apply<S>( N.Read( x, ref i ), (int)R.Of( ref i ) ) & mask ) );
	}
}

public struct Extract<S, D, N, M, K> : IOp where S : struct, ISize where D : struct, IIndex where N : struct, IIndex where M : struct, IIndex where K : struct, INumber
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		int shift = (int)K.Of( ref i );
		ulong high = Reg.Trim<S>( N.Read( x, ref i ) );
		ulong low = Reg.Trim<S>( M.Read( x, ref i ) );
		D.Write( x, ref i, Reg.Trim<S>( shift == 0 ? low : low >> shift | high << ((typeof( S ) == typeof( X ) ? 64 : 32) - shift) ) );
	}
}

public struct ShiftVariable<F, S, D, N, M> : IOp where F : struct, IShift where S : struct, ISize where D : struct, IIndex where N : struct, IIndex where M : struct, IIndex
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
		=> D.Write( x, ref i, Reg.Trim<S>( F.Apply<S>( Reg.Trim<S>( N.Read( x, ref i ) ), (int)M.Read( x, ref i ) & (typeof( S ) == typeof( X ) ? 63 : 31) ) ) );
}

public struct Divide<S, G, D, N, M> : IOp where S : struct, ISize where G : struct, ISwitch where D : struct, IIndex where N : struct, IIndex where M : struct, IIndex
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		ulong a = Reg.Trim<S>( N.Read( x, ref i ) );
		ulong b = Reg.Trim<S>( M.Read( x, ref i ) );
		ulong result;
		if ( b == 0 ) result = 0;
		else if ( typeof( G ) != typeof( Yes ) ) result = a / b;
		else if ( typeof( S ) == typeof( X ) ) result = (long)b == -1 ? 0 - a : (ulong)((long)a / (long)b);
		else result = (int)b == -1 ? 0 - a : (ulong)((int)a / (int)b);
		D.Write( x, ref i, typeof( S ) == typeof( X ) ? result : (uint)result );
	}
}

public struct MultiplyAdd<S, G, D, N, M, A> : IOp
	where S : struct, ISize where G : struct, ISwitch where D : struct, IIndex where N : struct, IIndex where M : struct, IIndex where A : struct, IIndex
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		ulong product = N.Read( x, ref i ) * M.Read( x, ref i );
		ulong addend = A.Read( x, ref i );
		D.Write( x, ref i, Reg.Trim<S>( typeof( G ) == typeof( Yes ) ? addend - product : addend + product ) );
	}
}

public struct MultiplyLong<E, G, D, N, M, A> : IOp
	where E : struct, IExtend where G : struct, ISwitch where D : struct, IIndex where N : struct, IIndex where M : struct, IIndex where A : struct, IIndex
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		ulong product = E.Apply( N.Read( x, ref i ) ) * E.Apply( M.Read( x, ref i ) );
		ulong addend = A.Read( x, ref i );
		D.Write( x, ref i, typeof( G ) == typeof( Yes ) ? addend - product : addend + product );
	}
}

public struct MultiplyHigh<G, D, N, M> : IOp where G : struct, ISwitch where D : struct, IIndex where N : struct, IIndex where M : struct, IIndex
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		ulong a = N.Read( x, ref i );
		ulong b = M.Read( x, ref i );
		D.Write( x, ref i, typeof( G ) == typeof( Yes ) ? (ulong)Math.BigMul( (long)a, (long)b, out _ ) : Math.BigMul( a, b, out _ ) );
	}
}

public struct Crc<D, N, M, B, K> : IShared where D : struct, IIndex where N : struct, IIndex where M : struct, IIndex where B : struct, INumber where K : struct, INumber
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
		=> D.Write( x, ref i, Alu.Crc32( (uint)N.Read( x, ref i ), M.Read( x, ref i ), (int)B.Of( ref i ), (uint)K.Of( ref i ) ) );
}

public interface IBitOp
{
	static abstract ulong Apply<S>( ulong value ) where S : struct, ISize;
}

public struct ReverseBits : IBitOp
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Apply<S>( ulong value ) where S : struct, ISize => typeof( S ) == typeof( X ) ? Alu.Reverse( value ) : Alu.Reverse( value ) >> 32;
}

public struct ReverseBytes16 : IBitOp
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Apply<S>( ulong value ) where S : struct, ISize => (value >> 8 & 0x00FF00FF00FF00FF) | (value & 0x00FF00FF00FF00FF) << 8;
}

public struct ReverseBytes32 : IBitOp
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Apply<S>( ulong value ) where S : struct, ISize => BitOperations.RotateRight( System.Buffers.Binary.BinaryPrimitives.ReverseEndianness( value ), 32 );
}

public struct ReverseBytes64 : IBitOp
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Apply<S>( ulong value ) where S : struct, ISize => System.Buffers.Binary.BinaryPrimitives.ReverseEndianness( value );
}

public struct CountZeros : IBitOp
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Apply<S>( ulong value ) where S : struct, ISize
		=> typeof( S ) == typeof( X ) ? (ulong)BitOperations.LeadingZeroCount( value ) : (ulong)BitOperations.LeadingZeroCount( (uint)value );
}

public struct CountSigns : IBitOp
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Apply<S>( ulong value ) where S : struct, ISize
		=> typeof( S ) == typeof( X )
			? (ulong)BitOperations.LeadingZeroCount( (value ^ (ulong)((long)value >> 63)) << 1 | 1 )
			: (ulong)BitOperations.LeadingZeroCount( ((uint)value ^ (uint)((int)value >> 31)) << 1 | 1 );
}

public struct BitUnary<F, S, D, N> : IOp where F : struct, IBitOp where S : struct, ISize where D : struct, IIndex where N : struct, IIndex
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i ) => D.Write( x, ref i, Reg.Trim<S>( F.Apply<S>( N.Read( x, ref i ) ) ) );
}

public struct Select<S, Q, D, N, M, V, P> : IOp
	where S : struct, ISize where Q : struct, ICondition where D : struct, IIndex where N : struct, IIndex where M : struct, IIndex where V : struct, ISwitch
	where P : struct, ISwitch
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		ulong a = N.Read( x, ref i );
		ulong b = M.Read( x, ref i );
		if ( typeof( V ) == typeof( Yes ) ) b = ~b;
		if ( typeof( P ) == typeof( Yes ) ) b++;
		D.Write( x, ref i, Reg.Trim<S>( Q.Holds( t, x, v, ref i ) ? a : b ) );
	}
}

public struct CompareIf<S, G, Q, N, B, K> : IOp
	where S : struct, ISize where G : struct, ISwitch where Q : struct, ICondition where N : struct, IIndex where B : struct, IValue where K : struct, INumber
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		if ( !Q.Holds( t, x, v, ref i ) )
		{
			t.Nzcv = (uint)K.Of( ref i ) << 28;
			return;
		}

		ulong a = N.Read( x, ref i );
		ulong b = B.Get( x, ref i );
		if ( typeof( G ) == typeof( Yes ) )
			Alu.Subtract<S>( t, a, b );
		else
			Alu.AddWithCarry<S>( t, a, b, false );
	}
}
