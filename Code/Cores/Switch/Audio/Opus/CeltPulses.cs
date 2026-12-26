using System.Numerics;

namespace Emulotl.Switch;

public static class CeltPulses
{
	private const int MaximumWidth = 176;
	private const int Rows = 15;
	private const int Columns = MaximumWidth + 1;

	private static readonly uint[] _counts = MakeCounts();
	private static readonly int[] _spreadFactors = [0, 15, 10, 5];

	private static uint[] MakeCounts()
	{
		uint[] counts = new uint[Rows * Columns];
		counts[0] = 1;
		for ( int row = 1; row < Rows; row++ )
		{
			for ( int column = 1; column < Columns; column++ )
				counts[row * Columns + column] = counts[(row - 1) * Columns + column] + counts[row * Columns + column - 1] + counts[(row - 1) * Columns + column - 1];
		}

		return counts;
	}

	private static uint Count( int width, int pulses )
		=> _counts[Math.Min( width, pulses ) * Columns + Math.Max( width, pulses )];

	public static int Read( OpusReader reader, Span<float> shape, int pulses, CeltSpread spread, int blocks, float gain )
	{
		Span<int> vector = stackalloc int[shape.Length];
		int energy = ReadVector( reader, vector, pulses );

		float scale = gain / MathF.Sqrt( energy );
		for ( int i = 0; i < shape.Length; i++ )
			shape[i] = scale * vector[i];

		Rotate( shape, pulses, spread, blocks );
		return GetMask( vector, blocks );
	}

	private static int ReadVector( OpusReader reader, Span<int> vector, int pulses )
	{
		uint total = Count( vector.Length, pulses ) + Count( vector.Length, pulses + 1 );
		uint index = (uint)reader.ReadUniform( (int)total );
		int energy = 0;
		for ( int i = 0; i < vector.Length; i++ )
		{
			int width = vector.Length - i;
			uint negative = Count( width, pulses + 1 );
			bool isNegative = index >= negative;
			if ( isNegative )
				index -= negative;

			int left = pulses;
			while ( Count( width, left ) > index )
				left--;
			index -= Count( width, left );

			int value = pulses - left;
			vector[i] = isNegative ? -value : value;
			energy += value * value;
			pulses = left;
		}

		return energy;
	}

	private static int GetMask( ReadOnlySpan<int> vector, int blocks )
	{
		if ( blocks == 1 )
			return 1;

		int size = vector.Length / blocks;
		int mask = 0;
		for ( int i = 0; i < blocks; i++ )
		{
			if ( vector.Slice( i * size, size ).IndexOfAnyExcept( 0 ) >= 0 )
				mask |= 1 << i;
		}

		return mask;
	}

	private static void Rotate( Span<float> shape, int pulses, CeltSpread spread, int blocks )
	{
		if ( 2 * pulses >= shape.Length || spread == CeltSpread.None )
			return;

		float gain = (float)shape.Length / (shape.Length + _spreadFactors[(int)spread] * pulses);
		float angle = 0.5f * gain * gain;
		float cosine = MathF.Cos( 0.5f * MathF.PI * angle );
		float sine = MathF.Cos( 0.5f * MathF.PI * (1 - angle) );

		int stride = 0;
		if ( shape.Length >= 8 * blocks )
		{
			stride = 1;
			while ( (stride * stride + stride) * blocks + (blocks >> 2) < shape.Length )
				stride++;
		}

		int size = shape.Length / blocks;
		for ( int i = 0; i < blocks; i++ )
		{
			Span<float> part = shape.Slice( i * size, size );
			if ( stride > 0 )
				Rotate( part, stride, sine, cosine );
			Rotate( part, 1, cosine, sine );
		}
	}

	private static void Rotate( Span<float> shape, int stride, float cosine, float sine )
	{
		for ( int i = 0; i < shape.Length - stride; i++ )
			Turn( ref shape[i], ref shape[i + stride], cosine, sine );
		for ( int i = shape.Length - 2 * stride - 1; i >= 0; i-- )
			Turn( ref shape[i], ref shape[i + stride], cosine, sine );
	}

	private static void Turn( ref float first, ref float second, float cosine, float sine )
		=> (first, second) = (cosine * first - sine * second, cosine * second + sine * first);

	public static void Normalize( Span<float> shape, float gain )
	{
		float energy = 1e-15f;
		foreach ( float value in shape )
			energy += value * value;

		float scale = gain / MathF.Sqrt( energy );
		foreach ( ref float value in shape )
			value *= scale;
	}
}
