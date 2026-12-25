using System.Numerics;

namespace Emulotl.Switch;

public static class Aes
{
	private static readonly byte[] Box = new byte[256];
	private static readonly byte[] InverseBox = new byte[256];

	static Aes()
	{
		byte p = 1;
		byte q = 1;
		do
		{
			p = (byte)(p ^ p << 1 ^ (p & 0x80) / 0x80 * 0x1B);
			q ^= (byte)(q << 1);
			q ^= (byte)(q << 2);
			q ^= (byte)(q << 4);
			if ( (q & 0x80) != 0 ) q ^= 0x09;
			byte value = (byte)(q ^ Rotate( q, 1 ) ^ Rotate( q, 2 ) ^ Rotate( q, 3 ) ^ Rotate( q, 4 ) ^ 0x63);
			Box[p] = value;
			InverseBox[value] = p;
		}
		while ( p != 1 );

		Box[0] = 0x63;
		InverseBox[0x63] = 0;
	}

	public static byte Substitute( byte value ) => Box[value];

	private static byte Rotate( byte value, int count ) => (byte)(value << count | value >> (8 - count));

	private static byte Multiply( byte a, int b )
	{
		int result = 0;
		int factor = a;
		for ( ; b != 0; b >>= 1 )
		{
			if ( (b & 1) != 0 ) result ^= factor;
			factor = factor << 1 ^ (factor >> 7) * 0x11B;
		}

		return (byte)result;
	}

	public static void SubstituteAndShift( ulong[] v, int d, int n, bool inverse )
	{
		ulong low = v[d * 2] ^ v[n * 2];
		ulong high = v[d * 2 + 1] ^ v[n * 2 + 1];
		byte[] box = inverse ? InverseBox : Box;
		ulong resultLow = 0;
		ulong resultHigh = 0;
		for ( int i = 0; i < 16; i++ )
		{
			int from = (inverse ? i + (i & 3) * 12 : i + (i & 3) * 4) & 15;
			ulong value = box[(byte)(from < 8 ? low >> (from * 8) : high >> (from * 8 - 64))];
			if ( i < 8 ) resultLow |= value << (i * 8);
			else resultHigh |= value << (i * 8 - 64);
		}

		Vector.Set( v, d, resultLow, resultHigh );
	}

	public static void MixColumns( ulong[] v, int d, int n, bool inverse )
	{
		Vector.Set( v, d, Mix( v[n * 2], inverse ), Mix( v[n * 2 + 1], inverse ) );
	}

	private static ulong Mix( ulong value, bool inverse )
	{
		ulong result = 0;
		for ( int i = 0; i < 8; i++ )
		{
			int column = i & 4;
			byte a = (byte)(value >> ((column | i & 3) * 8));
			byte b = (byte)(value >> ((column | (i + 1) & 3) * 8));
			byte c = (byte)(value >> ((column | (i + 2) & 3) * 8));
			byte e = (byte)(value >> ((column | (i + 3) & 3) * 8));
			int mixed = inverse
				? Multiply( a, 14 ) ^ Multiply( b, 11 ) ^ Multiply( c, 13 ) ^ Multiply( e, 9 )
				: Multiply( a, 2 ) ^ Multiply( b, 3 ) ^ c ^ e;
			result |= (ulong)(byte)mixed << (i * 8);
		}

		return result;
	}
}

public struct AesRound<G, D, N> : IShared where G : struct, ISwitch where D : struct, IIndex where N : struct, IIndex
{
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i ) => Aes.SubstituteAndShift( v, D.Of( ref i ), N.Of( ref i ), typeof( G ) == typeof( Yes ) );
}

public struct AesMix<G, D, N> : IShared where G : struct, ISwitch where D : struct, IIndex where N : struct, IIndex
{
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i ) => Aes.MixColumns( v, D.Of( ref i ), N.Of( ref i ), typeof( G ) == typeof( Yes ) );
}

public enum Sha1Kind
{
	Choose,
	Parity,
	Majority,
}

public struct Sha1Hash<K, D, N, M> : IShared where K : struct, IConst where D : struct, IIndex where N : struct, IIndex where M : struct, IIndex
{
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		int d = D.Of( ref i );
		int m = M.Of( ref i );
		uint a = (uint)v[d * 2];
		uint b = (uint)(v[d * 2] >> 32);
		uint c = (uint)v[d * 2 + 1];
		uint e = (uint)(v[d * 2 + 1] >> 32);
		uint last = (uint)v[N.Of( ref i ) * 2];
		for ( int round = 0; round < 4; round++ )
		{
			uint mixed = (Sha1Kind)K.Value switch
			{
				Sha1Kind.Choose => (c ^ e) & b ^ e,
				Sha1Kind.Parity => b ^ c ^ e,
				_ => b & c | (b | c) & e,
			};
			uint next = last + BitOperations.RotateLeft( a, 5 ) + mixed + (uint)Lane.Get<LaneS>( v, m, round );
			last = e;
			e = c;
			c = BitOperations.RotateLeft( b, 30 );
			b = a;
			a = next;
		}

		Vector.Set( v, d, a | (ulong)b << 32, c | (ulong)e << 32 );
	}
}

public struct Sha1Rotate<D, N> : IShared where D : struct, IIndex where N : struct, IIndex
{
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i ) => Vector.Set( v, D.Of( ref i ), BitOperations.RotateLeft( (uint)v[N.Of( ref i ) * 2], 30 ), 0 );
}

public struct Sha1Schedule0<D, N, M> : IShared where D : struct, IIndex where N : struct, IIndex where M : struct, IIndex
{
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		int d = D.Of( ref i ) * 2;
		int n = N.Of( ref i ) * 2;
		int m = M.Of( ref i ) * 2;
		ulong low = v[d + 1] ^ v[d] ^ v[m];
		ulong high = v[n] ^ v[d + 1] ^ v[m + 1];
		v[d] = low;
		v[d + 1] = high;
	}
}

public struct Sha1Schedule1<D, N> : IShared where D : struct, IIndex where N : struct, IIndex
{
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		int d = D.Of( ref i ) * 2;
		int n = N.Of( ref i ) * 2;
		ulong low = v[d] ^ (v[n] >> 32 | v[n + 1] << 32);
		ulong high = v[d + 1] ^ v[n + 1] >> 32;
		uint first = BitOperations.RotateLeft( (uint)low, 1 );
		uint second = BitOperations.RotateLeft( (uint)(low >> 32), 1 );
		uint third = BitOperations.RotateLeft( (uint)high, 1 );
		uint fourth = BitOperations.RotateLeft( (uint)(high >> 32), 1 ) ^ BitOperations.RotateLeft( (uint)low, 2 );
		v[d] = first | (ulong)second << 32;
		v[d + 1] = third | (ulong)fourth << 32;
	}
}

public struct Sha256Hash<U, D, N, M> : IShared where U : struct, ISwitch where D : struct, IIndex where N : struct, IIndex where M : struct, IIndex
{
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		int first = typeof( U ) == typeof( Yes ) ? N.Of( ref i ) : D.Of( ref i );
		int second = typeof( U ) == typeof( Yes ) ? D.Of( ref i ) : N.Of( ref i );
		uint a = (uint)v[first * 2];
		uint b = (uint)(v[first * 2] >> 32);
		uint c = (uint)v[first * 2 + 1];
		uint d = (uint)(v[first * 2 + 1] >> 32);
		uint e = (uint)v[second * 2];
		uint f = (uint)(v[second * 2] >> 32);
		uint g = (uint)v[second * 2 + 1];
		uint h = (uint)(v[second * 2 + 1] >> 32);
		for ( int round = 0; round < 4; round++ )
		{
			uint upper = BitOperations.RotateRight( e, 6 ) ^ BitOperations.RotateRight( e, 11 ) ^ BitOperations.RotateRight( e, 25 );
			uint lower = BitOperations.RotateRight( a, 2 ) ^ BitOperations.RotateRight( a, 13 ) ^ BitOperations.RotateRight( a, 22 );
			uint sum = h + upper + ((f ^ g) & e ^ g) + (uint)Lane.Get<LaneS>( v, M.Of( ref i ), round );
			uint next = sum + lower + (a & b | (a | b) & c);
			h = g;
			g = f;
			f = e;
			e = d + sum;
			d = c;
			c = b;
			b = a;
			a = next;
		}

		if ( typeof( U ) == typeof( Yes ) )
			Vector.Set( v, D.Of( ref i ), e | (ulong)f << 32, g | (ulong)h << 32 );
		else
			Vector.Set( v, D.Of( ref i ), a | (ulong)b << 32, c | (ulong)d << 32 );
	}
}

public struct Sha256Schedule0<D, N> : IShared where D : struct, IIndex where N : struct, IIndex
{
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		int d = D.Of( ref i );
		uint next = (uint)v[N.Of( ref i ) * 2];
		for ( int lane = 0; lane < 4; lane++ )
		{
			uint value = lane < 3 ? (uint)Lane.Get<LaneS>( v, d, lane + 1 ) : next;
			uint mixed = BitOperations.RotateRight( value, 7 ) ^ BitOperations.RotateRight( value, 18 ) ^ value >> 3;
			Lane.Set<LaneS>( v, d, lane, Lane.Get<LaneS>( v, d, lane ) + mixed );
		}
	}
}

public struct Sha256Schedule1<D, N, M> : IShared where D : struct, IIndex where N : struct, IIndex where M : struct, IIndex
{
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		int n = N.Of( ref i );
		int m = M.Of( ref i );
		int d = D.Of( ref i );
		uint first = Sum( v, d, 0, (uint)Lane.Get<LaneS>( v, n, 1 ), (uint)Lane.Get<LaneS>( v, m, 2 ) );
		uint second = Sum( v, d, 1, (uint)Lane.Get<LaneS>( v, n, 2 ), (uint)Lane.Get<LaneS>( v, m, 3 ) );
		uint third = Sum( v, d, 2, (uint)Lane.Get<LaneS>( v, n, 3 ), first );
		uint fourth = Sum( v, d, 3, (uint)Lane.Get<LaneS>( v, m, 0 ), second );
		Vector.Set( v, d, first | (ulong)second << 32, third | (ulong)fourth << 32 );
	}

	private static uint Sum( ulong[] v, int d, int lane, uint addend, uint value )
		=> (uint)Lane.Get<LaneS>( v, d, lane ) + addend + (BitOperations.RotateRight( value, 17 ) ^ BitOperations.RotateRight( value, 19 ) ^ value >> 10);
}
