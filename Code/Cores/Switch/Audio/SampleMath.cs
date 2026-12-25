namespace Emulotl.Switch;

public static class SampleMath
{
	public static void Add( ReadOnlySpan<float> source, Span<float> target, float volume )
	{
		source = source[..target.Length];
		for ( int i = 0; i < target.Length; i++ )
			target[i] += MathF.Round( source[i] * volume );
	}

	public static float AddRamp( ReadOnlySpan<float> source, Span<float> target, float from, float to )
	{
		float step = (to - from) / target.Length;
		float last = 0f;
		source = source[..target.Length];
		for ( int i = 0; i < target.Length; i++ )
		{
			last = MathF.Round( source[i] * from );
			target[i] += last;
			from += step;
		}

		return last;
	}

	public static void Scale( Span<float> samples, float volume )
	{
		for ( int i = 0; i < samples.Length; i++ )
			samples[i] = MathF.Round( samples[i] * volume );
	}

	public static void ScaleRamp( Span<float> samples, float from, float to )
	{
		float step = (to - from) / samples.Length;
		for ( int i = 0; i < samples.Length; i++ )
		{
			samples[i] = MathF.Round( samples[i] * from );
			from += step;
		}
	}

	public static void Truncate( Span<float> samples )
	{
		for ( int i = 0; i < samples.Length; i++ )
			samples[i] = (int)samples[i];
	}

	public static float DecibelsToGain( float decibels ) => MathF.Pow( 10f, decibels / 20f );

	public static float PowerOfTen( float exponent ) => exponent switch
	{
		>= 0f => 1f,
		<= -5.3f => 0f,
		_ => MathF.Pow( 10f, exponent ),
	};
}
