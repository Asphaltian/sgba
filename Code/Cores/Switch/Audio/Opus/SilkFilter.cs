namespace Emulotl.Switch;

public static class SilkFilter
{
	public const int MaximumOrder = 16;

	private const int StabilizeSteps = 16;
	private const int SpacingSteps = 20;
	private const int GainLimit = 16773022;
	private const int LeastGain = 107374;

	private static readonly byte[] _wideOrder = [0, 15, 8, 7, 4, 11, 12, 3, 2, 13, 10, 5, 6, 9, 14, 1];
	private static readonly byte[] _narrowOrder = [0, 9, 6, 3, 4, 5, 8, 1, 2, 7];

	public static void KeepSpaced( Span<short> lines, ReadOnlySpan<short> spacing )
	{
		int count = lines.Length;
		for ( int step = 0; step < SpacingSteps; step++ )
		{
			int worst = lines[0] - spacing[0];
			int index = 0;
			for ( int i = 1; i <= count; i++ )
			{
				int difference = (i < count ? lines[i] : 1 << 15) - lines[i - 1] - spacing[i];
				if ( difference < worst )
					(worst, index) = (difference, i);
			}

			if ( worst >= 0 )
				return;

			if ( index == 0 )
				lines[0] = spacing[0];
			else if ( index == count )
				lines[count - 1] = (short)((1 << 15) - spacing[count]);
			else
				Separate( lines, spacing, index );
		}

		Sort( lines, spacing );
	}

	private static void Separate( Span<short> lines, ReadOnlySpan<short> spacing, int index )
	{
		int half = spacing[index] >> 1;
		int least = half;
		foreach ( short gap in spacing[..index] )
			least += gap;

		int most = (1 << 15) - half;
		foreach ( short gap in spacing[(index + 1)..] )
			most -= gap;

		int middle = SilkMath.Round( lines[index - 1] + lines[index], 1 );
		middle = middle < least ? least : Math.Min( middle, most );
		lines[index - 1] = (short)(middle - half);
		lines[index] = (short)(lines[index - 1] + spacing[index]);
	}

	private static void Sort( Span<short> lines, ReadOnlySpan<short> spacing )
	{
		lines.Sort();
		int count = lines.Length;
		lines[0] = Math.Max( lines[0], spacing[0] );
		for ( int i = 1; i < count; i++ )
			lines[i] = Math.Max( lines[i], SilkMath.Clip( lines[i - 1] + spacing[i] ) );

		lines[count - 1] = (short)Math.Min( lines[count - 1], (1 << 15) - spacing[count] );
		for ( int i = count - 2; i >= 0; i-- )
			lines[i] = (short)Math.Min( lines[i], lines[i + 1] - spacing[i + 1] );
	}

	public static void FromLines( Span<short> filter, ReadOnlySpan<short> lines )
	{
		int order = lines.Length;
		int half = order / 2;
		byte[] positions = order == MaximumOrder ? _wideOrder : _narrowOrder;
		Span<int> cosines = stackalloc int[order];
		for ( int i = 0; i < order; i++ )
		{
			int index = lines[i] >> 8;
			int cosine = SilkSpectrumTables.Cosines[index];
			int slope = SilkSpectrumTables.Cosines[index + 1] - cosine;
			cosines[positions[i]] = SilkMath.Round( (cosine << 8) + slope * (lines[i] - (index << 8)), 4 );
		}

		Span<int> even = stackalloc int[half + 1];
		Span<int> odd = stackalloc int[half + 1];
		Expand( even, cosines );
		Expand( odd, cosines[1..] );

		Span<int> wide = stackalloc int[order];
		for ( int i = 0; i < half; i++ )
		{
			int sum = even[i + 1] + even[i];
			int difference = odd[i + 1] - odd[i];
			wide[i] = -difference - sum;
			wide[order - 1 - i] = difference - sum;
		}

		Fit( filter, wide );
		for ( int i = 0; i < StabilizeSteps && !IsStable( filter[..order] ); i++ )
		{
			Soften( wide, 65536 - (2 << i) );
			for ( int j = 0; j < order; j++ )
				filter[j] = (short)SilkMath.Round( wide[j], 5 );
		}
	}

	private static void Expand( Span<int> polynomial, ReadOnlySpan<int> cosines )
	{
		polynomial[0] = 1 << 16;
		polynomial[1] = -cosines[0];
		for ( int i = 1; i < polynomial.Length - 1; i++ )
		{
			long factor = cosines[2 * i];
			polynomial[i + 1] = (polynomial[i - 1] << 1) - (int)SilkMath.Round( factor * polynomial[i], 16 );
			for ( int j = i; j > 1; j-- )
				polynomial[j] += polynomial[j - 2] - (int)SilkMath.Round( factor * polynomial[j - 1], 16 );
			polynomial[1] -= (int)factor;
		}
	}

	private static void Fit( Span<short> filter, Span<int> wide )
	{
		for ( int step = 0; step < 10; step++ )
		{
			int index = 0;
			int largest = 0;
			for ( int i = 0; i < wide.Length; i++ )
			{
				if ( Math.Abs( wide[i] ) > largest )
					(largest, index) = (Math.Abs( wide[i] ), i);
			}

			largest = SilkMath.Round( largest, 5 );
			if ( largest <= short.MaxValue )
				break;

			largest = Math.Min( largest, 163838 );
			Soften( wide, 65470 - (largest - short.MaxValue << 14) / (largest * (index + 1) >> 2) );
		}

		for ( int i = 0; i < wide.Length; i++ )
		{
			int value = SilkMath.Round( wide[i], 5 );
			filter[i] = SilkMath.Clip( value );
			if ( filter[i] != value )
				wide[i] = filter[i] << 5;
		}
	}

	private static void Soften( Span<int> filter, int factor )
	{
		int step = factor - 65536;
		foreach ( ref int value in filter )
		{
			value = SilkMath.Multiply( factor, value );
			factor += SilkMath.Round( factor * step, 16 );
		}
	}

	private static bool IsStable( ReadOnlySpan<short> filter )
	{
		Span<int> wide = stackalloc int[filter.Length];
		int sum = 0;
		for ( int i = 0; i < filter.Length; i++ )
		{
			sum += filter[i];
			wide[i] = filter[i] << 12;
		}

		if ( sum >= 4096 )
			return false;

		int gain = 1 << 30;
		for ( int last = filter.Length - 1; last >= 0; last-- )
		{
			if ( Math.Abs( wide[last] ) > GainLimit )
				return false;

			int reflection = -(wide[last] << 7);
			int rest = (1 << 30) - SilkMath.MultiplyTop( reflection, reflection );
			gain = SilkMath.MultiplyTop( gain, rest ) << 2;
			if ( gain < LeastGain || !Reduce( wide[..last], reflection, rest ) )
				return false;
		}

		return true;
	}

	private static bool Reduce( Span<int> filter, int reflection, int rest )
	{
		int shift = OpusReader.BitLength( (uint)rest );
		int inverse = SilkMath.Invert( rest, shift + 30 );
		for ( int i = 0; i < filter.Length + 1 >> 1; i++ )
		{
			int mirror = filter.Length - 1 - i;
			(int first, int second) = (filter[i], filter[mirror]);
			long newFirst = SilkMath.Round( (long)Subtract( first, second, reflection ) * inverse, shift );
			long newSecond = SilkMath.Round( (long)Subtract( second, first, reflection ) * inverse, shift );
			if ( newFirst != (int)newFirst || newSecond != (int)newSecond )
				return false;

			filter[i] = (int)newFirst;
			filter[mirror] = (int)newSecond;
		}

		return true;
	}

	private static int Subtract( int value, int other, int reflection )
		=> SilkMath.Clip( (long)value - (int)SilkMath.Round( (long)other * reflection, 31 ) );
}
