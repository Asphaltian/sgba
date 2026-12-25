using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace Emulotl.Switch;

public sealed class Vp9Transform
{
	private const int LargestSize = 32;
	private const int Precision = 14;
	private const int LosslessShift = 2;
	private const int VerticalSine = 1;
	private const int HorizontalSine = 2;

	private const int Cos1 = 16364;
	private const int Cos2 = 16305;
	private const int Cos3 = 16207;
	private const int Cos4 = 16069;
	private const int Cos5 = 15893;
	private const int Cos6 = 15679;
	private const int Cos7 = 15426;
	private const int Cos8 = 15137;
	private const int Cos9 = 14811;
	private const int Cos10 = 14449;
	private const int Cos11 = 14053;
	private const int Cos12 = 13623;
	private const int Cos13 = 13160;
	private const int Cos14 = 12665;
	private const int Cos15 = 12140;
	private const int Cos16 = 11585;
	private const int Cos17 = 11003;
	private const int Cos18 = 10394;
	private const int Cos19 = 9760;
	private const int Cos20 = 9102;
	private const int Cos21 = 8423;
	private const int Cos22 = 7723;
	private const int Cos23 = 7005;
	private const int Cos24 = 6270;
	private const int Cos25 = 5520;
	private const int Cos26 = 4756;
	private const int Cos27 = 3981;
	private const int Cos28 = 3196;
	private const int Cos29 = 2404;
	private const int Cos30 = 1606;
	private const int Cos31 = 804;
	private const int Sin1 = 5283;
	private const int Sin2 = 9929;
	private const int Sin3 = 13377;
	private const int Sin4 = 15212;

	private static ReadOnlySpan<byte> FinalShifts => [4, 5, 6, 6];

	private readonly int[] _lines = new int[LargestSize * LargestSize];
	private readonly int[] _output = new int[LargestSize];

	public void AddFlat( int coefficient, int transform, byte[] plane, int start, int stride )
	{
		int size = 4 << transform;
		int shift = FinalShifts[transform];
		int value = Round( Round( coefficient * Cos16 ) * Cos16 ) + (1 << shift - 1) >> shift;
		const int Bias = 256;
		ulong change = (ulong)(Math.Clamp( value, -255, 255 ) + Bias) * Vp9Lanes.Ones;
		for ( int y = 0; y < size; y++, start += stride )
		{
			if ( size == 4 )
			{
				Span<byte> pixels = plane.AsSpan( start, sizeof( uint ) );
				BinaryPrimitives.WriteUInt32LittleEndian( pixels, (uint)Add( BinaryPrimitives.ReadUInt32LittleEndian( pixels ), change, Bias ) );
				continue;
			}

			for ( int x = 0; x < size; x += sizeof( ulong ) )
			{
				Span<byte> pixels = plane.AsSpan( start + x, sizeof( ulong ) );
				BinaryPrimitives.WriteUInt64LittleEndian( pixels, Add( BinaryPrimitives.ReadUInt64LittleEndian( pixels ), change, Bias ) );
			}
		}
	}

	[MethodImpl( MethodImplOptions.AggressiveInlining )]
	private static ulong Add( ulong pixels, ulong change, int bias )
		=> Vp9Lanes.Clamp( (pixels & Vp9Lanes.Bytes) + change, bias ) | Vp9Lanes.Clamp( (pixels >> 8 & Vp9Lanes.Bytes) + change, bias ) << 8;

	public void Add( int[] coefficients, int transform, int kind, int usedRows, byte[] plane, int start, int stride )
	{
		int size = 4 << transform;
		int[] lines = _lines;
		int[] output = _output;
		Array.Clear( lines, 0, size * size );
		for ( int y = 0; y < usedRows; y++ )
		{
			Transform( coefficients, y * size, size, (kind & HorizontalSine) != 0, output );
			for ( int x = 0; x < size; x++ )
				lines[x * size + y] = output[x];
		}

		int shift = FinalShifts[transform];
		int half = 1 << shift - 1;
		for ( int x = 0; x < size; x++ )
		{
			Transform( lines, x * size, size, (kind & VerticalSine) != 0, output );
			for ( int y = 0, position = start + x; y < size; y++, position += stride )
				plane[position] = Clip( plane[position] + (output[y] + half >> shift) );
		}
	}

	public void AddLossless( int[] coefficients, byte[] plane, int start, int stride )
	{
		int[] lines = _lines;
		for ( int y = 0; y < 4; y++ )
		{
			int row = y * 4;
			InverseHadamard( coefficients[row] >> LosslessShift, coefficients[row + 1] >> LosslessShift, coefficients[row + 2] >> LosslessShift, coefficients[row + 3] >> LosslessShift );
			for ( int x = 0; x < 4; x++ )
				lines[x * 4 + y] = _output[x];
		}

		for ( int x = 0; x < 4; x++ )
		{
			int row = x * 4;
			InverseHadamard( lines[row], lines[row + 1], lines[row + 2], lines[row + 3] );
			for ( int y = 0, position = start + x; y < 4; y++, position += stride )
				plane[position] = Clip( plane[position] + _output[y] );
		}
	}

	private static byte Clip( int value ) => (byte)Math.Clamp( value, 0, byte.MaxValue );

	private static int Round( int value ) => value + (1 << Precision - 1) >> Precision;

	private static int Rotate( int first, int second, int firstFactor, int secondFactor ) => Round( first * firstFactor + second * secondFactor );

	private static void Transform( int[] input, int start, int size, bool isSine, int[] output )
	{
		switch ( size )
		{
			case 4 when isSine:
				InverseSine4( input, start, output );
				break;
			case 4:
				InverseCosine4( input, start, 1, output );
				break;
			case 8 when isSine:
				InverseSine8( input, start, output );
				break;
			case 8:
				InverseCosine8( input, start, 1, output );
				break;
			case 16 when isSine:
				InverseSine16( input, start, output );
				break;
			case 16:
				InverseCosine16( input, start, 1, output );
				break;
			default:
				InverseCosine32( input, start, output );
				break;
		}
	}

	private void InverseHadamard( int first, int second, int third, int fourth )
	{
		first += second;
		third -= fourth;
		int middle = first - third >> 1;
		fourth = middle - fourth;
		second = middle - second;
		_output[0] = first - fourth;
		_output[1] = fourth;
		_output[2] = second;
		_output[3] = third + second;
	}

	private static void InverseCosine4( int[] input, int start, int step, int[] output )
	{
		int first = input[start];
		int third = input[start + step * 2];
		int second = input[start + step];
		int fourth = input[start + step * 3];
		int sum = Round( (first + third) * Cos16 );
		int difference = Round( (first - third) * Cos16 );
		int low = Rotate( second, fourth, Cos24, -Cos8 );
		int high = Rotate( second, fourth, Cos8, Cos24 );
		output[0] = sum + high;
		output[1] = difference + low;
		output[2] = difference - low;
		output[3] = sum - high;
	}

	private static void InverseCosine8( int[] input, int start, int step, int[] output )
	{
		InverseCosine4( input, start, step * 2, output );
		int i1 = input[start + step];
		int i3 = input[start + step * 3];
		int i5 = input[start + step * 5];
		int i7 = input[start + step * 7];

		int a4 = Rotate( i1, i7, Cos28, -Cos4 );
		int a7 = Rotate( i1, i7, Cos4, Cos28 );
		int a5 = Rotate( i5, i3, Cos12, -Cos20 );
		int a6 = Rotate( i5, i3, Cos20, Cos12 );

		int b4 = a4 + a5;
		int b5 = a4 - a5;
		int b6 = a7 - a6;
		int b7 = a7 + a6;

		Mirror( output, 3, 4, b4 );
		Mirror( output, 2, 5, Round( (b6 - b5) * Cos16 ) );
		Mirror( output, 1, 6, Round( (b5 + b6) * Cos16 ) );
		Mirror( output, 0, 7, b7 );
	}

	[MethodImpl( MethodImplOptions.AggressiveInlining )]
	private static void Mirror( int[] output, int low, int high, int odd )
	{
		int even = output[low];
		output[low] = even + odd;
		output[high] = even - odd;
	}

	private static void InverseCosine16( int[] input, int start, int step, int[] output )
	{
		InverseCosine8( input, start, step * 2, output );
		int i1 = input[start + step];
		int i3 = input[start + step * 3];
		int i5 = input[start + step * 5];
		int i7 = input[start + step * 7];
		int i9 = input[start + step * 9];
		int i11 = input[start + step * 11];
		int i13 = input[start + step * 13];
		int i15 = input[start + step * 15];

		int a8 = Rotate( i1, i15, Cos30, -Cos2 );
		int a15 = Rotate( i1, i15, Cos2, Cos30 );
		int a9 = Rotate( i9, i7, Cos14, -Cos18 );
		int a14 = Rotate( i9, i7, Cos18, Cos14 );
		int a10 = Rotate( i5, i11, Cos22, -Cos10 );
		int a13 = Rotate( i5, i11, Cos10, Cos22 );
		int a11 = Rotate( i13, i3, Cos6, -Cos26 );
		int a12 = Rotate( i13, i3, Cos26, Cos6 );

		int b8 = a8 + a9;
		int b9 = a8 - a9;
		int b10 = a11 - a10;
		int b11 = a10 + a11;
		int b12 = a12 + a13;
		int b13 = a12 - a13;
		int b14 = a15 - a14;
		int b15 = a14 + a15;

		int c9 = Rotate( b9, b14, -Cos8, Cos24 );
		int c14 = Rotate( b9, b14, Cos24, Cos8 );
		int c10 = Rotate( b10, b13, -Cos24, -Cos8 );
		int c13 = Rotate( b10, b13, -Cos8, Cos24 );

		int d8 = b8 + b11;
		int d9 = c9 + c10;
		int d10 = c9 - c10;
		int d11 = b8 - b11;
		int d12 = b15 - b12;
		int d13 = c14 - c13;
		int d14 = c13 + c14;
		int d15 = b12 + b15;

		Mirror( output, 0, 15, d15 );
		Mirror( output, 1, 14, d14 );
		Mirror( output, 2, 13, Round( (d10 + d13) * Cos16 ) );
		Mirror( output, 3, 12, Round( (d11 + d12) * Cos16 ) );
		Mirror( output, 4, 11, Round( (d12 - d11) * Cos16 ) );
		Mirror( output, 5, 10, Round( (d13 - d10) * Cos16 ) );
		Mirror( output, 6, 9, d9 );
		Mirror( output, 7, 8, d8 );
	}

	private static void InverseCosine32( int[] input, int start, int[] output )
	{
		InverseCosine16( input, start, 2, output );
		ReadOnlySpan<int> line = input.AsSpan( start, LargestSize );

		int a16 = Rotate( line[1], line[31], Cos31, -Cos1 );
		int a31 = Rotate( line[1], line[31], Cos1, Cos31 );
		int a17 = Rotate( line[17], line[15], Cos15, -Cos17 );
		int a30 = Rotate( line[17], line[15], Cos17, Cos15 );
		int a18 = Rotate( line[9], line[23], Cos23, -Cos9 );
		int a29 = Rotate( line[9], line[23], Cos9, Cos23 );
		int a19 = Rotate( line[25], line[7], Cos7, -Cos25 );
		int a28 = Rotate( line[25], line[7], Cos25, Cos7 );
		int a20 = Rotate( line[5], line[27], Cos27, -Cos5 );
		int a27 = Rotate( line[5], line[27], Cos5, Cos27 );
		int a21 = Rotate( line[21], line[11], Cos11, -Cos21 );
		int a26 = Rotate( line[21], line[11], Cos21, Cos11 );
		int a22 = Rotate( line[13], line[19], Cos19, -Cos13 );
		int a25 = Rotate( line[13], line[19], Cos13, Cos19 );
		int a23 = Rotate( line[29], line[3], Cos3, -Cos29 );
		int a24 = Rotate( line[29], line[3], Cos29, Cos3 );

		int b16 = a16 + a17;
		int b17 = a16 - a17;
		int b18 = a19 - a18;
		int b19 = a18 + a19;
		int b20 = a20 + a21;
		int b21 = a20 - a21;
		int b22 = a23 - a22;
		int b23 = a22 + a23;
		int b24 = a24 + a25;
		int b25 = a24 - a25;
		int b26 = a27 - a26;
		int b27 = a26 + a27;
		int b28 = a28 + a29;
		int b29 = a28 - a29;
		int b30 = a31 - a30;
		int b31 = a30 + a31;

		int c17 = Rotate( b17, b30, -Cos4, Cos28 );
		int c30 = Rotate( b17, b30, Cos28, Cos4 );
		int c18 = Rotate( b18, b29, -Cos28, -Cos4 );
		int c29 = Rotate( b18, b29, -Cos4, Cos28 );
		int c21 = Rotate( b21, b26, -Cos20, Cos12 );
		int c26 = Rotate( b21, b26, Cos12, Cos20 );
		int c22 = Rotate( b22, b25, -Cos12, -Cos20 );
		int c25 = Rotate( b22, b25, -Cos20, Cos12 );

		int d16 = b16 + b19;
		int d17 = c17 + c18;
		int d18 = c17 - c18;
		int d19 = b16 - b19;
		int d20 = b23 - b20;
		int d21 = c22 - c21;
		int d22 = c21 + c22;
		int d23 = b20 + b23;
		int d24 = b24 + b27;
		int d25 = c25 + c26;
		int d26 = c25 - c26;
		int d27 = b24 - b27;
		int d28 = b31 - b28;
		int d29 = c30 - c29;
		int d30 = c29 + c30;
		int d31 = b28 + b31;

		int e18 = Rotate( d18, d29, -Cos8, Cos24 );
		int e29 = Rotate( d18, d29, Cos24, Cos8 );
		int e19 = Rotate( d19, d28, -Cos8, Cos24 );
		int e28 = Rotate( d19, d28, Cos24, Cos8 );
		int e20 = Rotate( d20, d27, -Cos24, -Cos8 );
		int e27 = Rotate( d20, d27, -Cos8, Cos24 );
		int e21 = Rotate( d21, d26, -Cos24, -Cos8 );
		int e26 = Rotate( d21, d26, -Cos8, Cos24 );

		int f20 = e19 - e20;
		int f21 = e18 - e21;
		int f22 = d17 - d22;
		int f23 = d16 - d23;
		int f24 = d31 - d24;
		int f25 = d30 - d25;
		int f26 = e29 - e26;
		int f27 = e28 - e27;

		Mirror( output, 0, 31, d24 + d31 );
		Mirror( output, 1, 30, d25 + d30 );
		Mirror( output, 2, 29, e26 + e29 );
		Mirror( output, 3, 28, e27 + e28 );
		Mirror( output, 4, 27, Round( (f20 + f27) * Cos16 ) );
		Mirror( output, 5, 26, Round( (f21 + f26) * Cos16 ) );
		Mirror( output, 6, 25, Round( (f22 + f25) * Cos16 ) );
		Mirror( output, 7, 24, Round( (f23 + f24) * Cos16 ) );
		Mirror( output, 8, 23, Round( (f24 - f23) * Cos16 ) );
		Mirror( output, 9, 22, Round( (f25 - f22) * Cos16 ) );
		Mirror( output, 10, 21, Round( (f26 - f21) * Cos16 ) );
		Mirror( output, 11, 20, Round( (f27 - f20) * Cos16 ) );
		Mirror( output, 12, 19, e19 + e20 );
		Mirror( output, 13, 18, e18 + e21 );
		Mirror( output, 14, 17, d17 + d22 );
		Mirror( output, 15, 16, d16 + d23 );
	}

	private static void InverseSine4( int[] input, int start, int[] output )
	{
		int first = input[start];
		int second = input[start + 1];
		int third = input[start + 2];
		int fourth = input[start + 3];
		int even = Sin1 * first + Sin4 * third + Sin2 * fourth;
		int odd = Sin2 * first - Sin1 * third - Sin4 * fourth;
		int middle = Sin3 * second;
		output[0] = Round( even + middle );
		output[1] = Round( odd + middle );
		output[2] = Round( Sin3 * (first - third + fourth) );
		output[3] = Round( even + odd - middle );
	}

	private static void InverseSine8( int[] input, int start, int[] output )
	{
		ReadOnlySpan<int> line = input.AsSpan( start, 8 );
		int s0 = Cos2 * line[7] + Cos30 * line[0];
		int s1 = Cos30 * line[7] - Cos2 * line[0];
		int s2 = Cos10 * line[5] + Cos22 * line[2];
		int s3 = Cos22 * line[5] - Cos10 * line[2];
		int s4 = Cos18 * line[3] + Cos14 * line[4];
		int s5 = Cos14 * line[3] - Cos18 * line[4];
		int s6 = Cos26 * line[1] + Cos6 * line[6];
		int s7 = Cos6 * line[1] - Cos26 * line[6];

		int a0 = Round( s0 + s4 );
		int a1 = Round( s1 + s5 );
		int a2 = Round( s2 + s6 );
		int a3 = Round( s3 + s7 );
		int a4 = Round( s0 - s4 );
		int a5 = Round( s1 - s5 );
		int a6 = Round( s2 - s6 );
		int a7 = Round( s3 - s7 );

		int t4 = Cos8 * a4 + Cos24 * a5;
		int t5 = Cos24 * a4 - Cos8 * a5;
		int t6 = Cos8 * a7 - Cos24 * a6;
		int t7 = Cos8 * a6 + Cos24 * a7;

		int b2 = a0 - a2;
		int b3 = a1 - a3;
		int b6 = Round( t4 - t6 );
		int b7 = Round( t5 - t7 );

		output[0] = a0 + a2;
		output[1] = -Round( t4 + t6 );
		output[2] = Round( Cos16 * (b6 + b7) );
		output[3] = -Round( Cos16 * (b2 + b3) );
		output[4] = Round( Cos16 * (b2 - b3) );
		output[5] = -Round( Cos16 * (b6 - b7) );
		output[6] = Round( t5 + t7 );
		output[7] = -(a1 + a3);
	}

	private static void InverseSine16( int[] input, int start, int[] output )
	{
		ReadOnlySpan<int> line = input.AsSpan( start, 16 );
		int s0 = line[15] * Cos1 + line[0] * Cos31;
		int s1 = line[15] * Cos31 - line[0] * Cos1;
		int s2 = line[13] * Cos5 + line[2] * Cos27;
		int s3 = line[13] * Cos27 - line[2] * Cos5;
		int s4 = line[11] * Cos9 + line[4] * Cos23;
		int s5 = line[11] * Cos23 - line[4] * Cos9;
		int s6 = line[9] * Cos13 + line[6] * Cos19;
		int s7 = line[9] * Cos19 - line[6] * Cos13;
		int s8 = line[7] * Cos17 + line[8] * Cos15;
		int s9 = line[7] * Cos15 - line[8] * Cos17;
		int s10 = line[5] * Cos21 + line[10] * Cos11;
		int s11 = line[5] * Cos11 - line[10] * Cos21;
		int s12 = line[3] * Cos25 + line[12] * Cos7;
		int s13 = line[3] * Cos7 - line[12] * Cos25;
		int s14 = line[1] * Cos29 + line[14] * Cos3;
		int s15 = line[1] * Cos3 - line[14] * Cos29;

		int a0 = Round( s0 + s8 );
		int a1 = Round( s1 + s9 );
		int a2 = Round( s2 + s10 );
		int a3 = Round( s3 + s11 );
		int a4 = Round( s4 + s12 );
		int a5 = Round( s5 + s13 );
		int a6 = Round( s6 + s14 );
		int a7 = Round( s7 + s15 );
		int a8 = Round( s0 - s8 );
		int a9 = Round( s1 - s9 );
		int a10 = Round( s2 - s10 );
		int a11 = Round( s3 - s11 );
		int a12 = Round( s4 - s12 );
		int a13 = Round( s5 - s13 );
		int a14 = Round( s6 - s14 );
		int a15 = Round( s7 - s15 );

		int t8 = a8 * Cos4 + a9 * Cos28;
		int t9 = a8 * Cos28 - a9 * Cos4;
		int t10 = a10 * Cos20 + a11 * Cos12;
		int t11 = a10 * Cos12 - a11 * Cos20;
		int t12 = a13 * Cos4 - a12 * Cos28;
		int t13 = a12 * Cos4 + a13 * Cos28;
		int t14 = a15 * Cos20 - a14 * Cos12;
		int t15 = a14 * Cos20 + a15 * Cos12;

		int b0 = a0 + a4;
		int b1 = a1 + a5;
		int b2 = a2 + a6;
		int b3 = a3 + a7;
		int b4 = a0 - a4;
		int b5 = a1 - a5;
		int b6 = a2 - a6;
		int b7 = a3 - a7;
		int b8 = Round( t8 + t12 );
		int b9 = Round( t9 + t13 );
		int b10 = Round( t10 + t14 );
		int b11 = Round( t11 + t15 );
		int b12 = Round( t8 - t12 );
		int b13 = Round( t9 - t13 );
		int b14 = Round( t10 - t14 );
		int b15 = Round( t11 - t15 );

		int u4 = b4 * Cos8 + b5 * Cos24;
		int u5 = b4 * Cos24 - b5 * Cos8;
		int u6 = b7 * Cos8 - b6 * Cos24;
		int u7 = b6 * Cos8 + b7 * Cos24;
		int u12 = b12 * Cos8 + b13 * Cos24;
		int u13 = b12 * Cos24 - b13 * Cos8;
		int u14 = b15 * Cos8 - b14 * Cos24;
		int u15 = b14 * Cos8 + b15 * Cos24;

		int c2 = b0 - b2;
		int c3 = b1 - b3;
		int c6 = Round( u4 - u6 );
		int c7 = Round( u5 - u7 );
		int c10 = b8 - b10;
		int c11 = b9 - b11;
		int c14 = Round( u12 - u14 );
		int c15 = Round( u13 - u15 );

		output[0] = b0 + b2;
		output[1] = -(b8 + b10);
		output[2] = Round( u12 + u14 );
		output[3] = -Round( u4 + u6 );
		output[4] = Round( Cos16 * (c6 + c7) );
		output[5] = Round( -Cos16 * (c14 + c15) );
		output[6] = Round( Cos16 * (c10 + c11) );
		output[7] = Round( -Cos16 * (c2 + c3) );
		output[8] = Round( Cos16 * (c2 - c3) );
		output[9] = Round( Cos16 * (c11 - c10) );
		output[10] = Round( Cos16 * (c14 - c15) );
		output[11] = Round( Cos16 * (c7 - c6) );
		output[12] = Round( u5 + u7 );
		output[13] = -Round( u13 + u15 );
		output[14] = b9 + b11;
		output[15] = -(b1 + b3);
	}
}
