namespace Emulotl.Switch;

public enum ResamplerQuality : byte
{
	Normal,
	Fine,
	Nearest,
}

public static class VoiceResampler
{
	public const int MaximumTaps = 8;

	private const int NormalTaps = 4;

	public static int CountTaps( ResamplerQuality quality ) => quality == ResamplerQuality.Fine ? MaximumTaps : NormalTaps;

	public static void Resample( Span<float> target, ReadOnlySpan<float> source, float ratio, ref float fraction, ResamplerQuality quality )
	{
		if ( quality == ResamplerQuality.Nearest )
		{
			Pick( target, source, ratio, ref fraction );
			return;
		}

		ResamplerCurve curve = ResamplerCurve.Find( ratio, quality == ResamplerQuality.Fine );
		if ( quality == ResamplerQuality.Fine )
			FilterFine( target, source, ratio, ref fraction, curve );
		else if ( ratio == 1f )
			FilterSteady( target, source, curve.GetWeights( fraction ) );
		else
			Filter( target, source, ratio, ref fraction, curve );
	}

	private static void Pick( Span<float> target, ReadOnlySpan<float> source, float ratio, ref float fraction )
	{
		int at = 0;
		for ( int i = 0; i < target.Length; i++ )
		{
			target[i] = source[at];
			at += Advance( ref fraction, ratio );
		}
	}

	private static void FilterSteady( Span<float> target, ReadOnlySpan<float> source, ReadOnlySpan<float> weights )
	{
		float first = weights[0];
		float second = weights[1];
		float third = weights[2];
		float fourth = weights[3];
		for ( int i = 0; i < target.Length; i++ )
		{
			ReadOnlySpan<float> samples = source.Slice( i, NormalTaps );
			target[i] = MathF.Round( samples[0] * first + samples[1] * second + (samples[2] * third + samples[3] * fourth) );
		}
	}

	private static void Filter( Span<float> target, ReadOnlySpan<float> source, float ratio, ref float fraction, ResamplerCurve curve )
	{
		int at = 0;
		for ( int i = 0; i < target.Length; i++ )
		{
			ReadOnlySpan<float> weights = curve.GetWeights( fraction );
			ReadOnlySpan<float> samples = source.Slice( at, NormalTaps );
			target[i] = MathF.Round( samples[0] * weights[0] + samples[1] * weights[1] + (samples[2] * weights[2] + samples[3] * weights[3]) );
			at += Advance( ref fraction, ratio );
		}
	}

	private static void FilterFine( Span<float> target, ReadOnlySpan<float> source, float ratio, ref float fraction, ResamplerCurve curve )
	{
		int at = 0;
		for ( int i = 0; i < target.Length; i++ )
		{
			ReadOnlySpan<float> weights = curve.GetWeights( fraction );
			ReadOnlySpan<float> samples = source.Slice( at, MaximumTaps );
			float low = samples[0] * weights[0] + samples[1] * weights[1] + (samples[2] * weights[2] + samples[3] * weights[3]);
			float high = samples[4] * weights[4] + samples[5] * weights[5] + (samples[6] * weights[6] + samples[7] * weights[7]);
			target[i] = MathF.Round( low + high );
			at += Advance( ref fraction, ratio );
		}
	}

	private static int Advance( ref float fraction, float ratio )
	{
		fraction += ratio;
		int step = (int)fraction;
		fraction -= step;
		return step;
	}
}
