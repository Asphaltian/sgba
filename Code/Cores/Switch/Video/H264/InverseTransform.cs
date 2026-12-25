namespace Emulotl.Switch;

public static class InverseTransform
{
	private const int SmallSize = 16;
	private const int LargeSize = 64;

	public static byte Clip( int value ) => (uint)value <= 255 ? (byte)value : value < 0 ? (byte)0 : (byte)255;

	public static void AddSmall( Span<int> block, Span<byte> target, int stride )
	{
		block = block[..SmallSize];
		for ( int i = 0; i < SmallSize; i += 4 )
		{
			int even = block[i] + block[i + 2];
			int odd = block[i] - block[i + 2];
			int low = (block[i + 1] >> 1) - block[i + 3];
			int high = block[i + 1] + (block[i + 3] >> 1);
			block[i] = even + high;
			block[i + 1] = odd + low;
			block[i + 2] = odd - low;
			block[i + 3] = even - high;
		}

		for ( int i = 0; i < 4; i++ )
		{
			int even = block[i] + block[i + 8] + 32;
			int odd = block[i] - block[i + 8] + 32;
			int low = (block[i + 4] >> 1) - block[i + 12];
			int high = block[i + 4] + (block[i + 12] >> 1);
			target[i] = Clip( target[i] + (even + high >> 6) );
			target[i + stride] = Clip( target[i + stride] + (odd + low >> 6) );
			target[i + stride * 2] = Clip( target[i + stride * 2] + (odd - low >> 6) );
			target[i + stride * 3] = Clip( target[i + stride * 3] + (even - high >> 6) );
		}

		block.Clear();
	}

	public static void AddLarge( Span<int> block, Span<byte> target, int stride )
	{
		block = block[..LargeSize];
		block[0] += 32;
		for ( int i = 0; i < LargeSize; i += 8 )
			TransformLine( block, i, 1 );
		for ( int i = 0; i < 8; i++ )
			TransformLine( block, i, 8 );

		for ( int y = 0; y < 8; y++ )
		{
			Span<byte> row = target.Slice( y * stride, 8 );
			Span<int> values = block.Slice( y * 8, 8 );
			for ( int x = 0; x < 8; x++ )
				row[x] = Clip( row[x] + (values[x] >> 6) );
		}

		block.Clear();
	}

	private static void TransformLine( Span<int> block, int start, int step )
	{
		ref int c0 = ref block[start];
		ref int c1 = ref block[start + step];
		ref int c2 = ref block[start + step * 2];
		ref int c3 = ref block[start + step * 3];
		ref int c4 = ref block[start + step * 4];
		ref int c5 = ref block[start + step * 5];
		ref int c6 = ref block[start + step * 6];
		ref int c7 = ref block[start + step * 7];

		int a0 = c0 + c4;
		int a2 = c0 - c4;
		int a4 = (c2 >> 1) - c6;
		int a6 = c2 + (c6 >> 1);
		int b0 = a0 + a6;
		int b2 = a2 + a4;
		int b4 = a2 - a4;
		int b6 = a0 - a6;

		int a1 = c5 - c3 - c7 - (c7 >> 1);
		int a3 = c1 + c7 - c3 - (c3 >> 1);
		int a5 = c7 - c1 + c5 + (c5 >> 1);
		int a7 = c3 + c5 + c1 + (c1 >> 1);
		int b1 = a1 + (a7 >> 2);
		int b3 = a3 + (a5 >> 2);
		int b5 = (a3 >> 2) - a5;
		int b7 = a7 - (a1 >> 2);

		c0 = b0 + b7;
		c1 = b2 + b5;
		c2 = b4 + b3;
		c3 = b6 + b1;
		c4 = b6 - b1;
		c5 = b4 - b3;
		c6 = b2 - b5;
		c7 = b0 - b7;
	}

	public static void TransformConstants( Span<int> block )
	{
		block = block[..SmallSize];
		for ( int i = 0; i < SmallSize; i += 4 )
			TransformConstantLine( block, i, 1 );
		for ( int i = 0; i < 4; i++ )
			TransformConstantLine( block, i, 4 );
	}

	private static void TransformConstantLine( Span<int> block, int start, int step )
	{
		int a = block[start] + block[start + step];
		int b = block[start + step * 2] + block[start + step * 3];
		int c = block[start] - block[start + step];
		int d = block[start + step * 2] - block[start + step * 3];
		block[start] = a + b;
		block[start + step] = a - b;
		block[start + step * 2] = c - d;
		block[start + step * 3] = c + d;
	}
}
