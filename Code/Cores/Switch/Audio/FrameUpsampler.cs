namespace Emulotl.Switch;

public sealed class FrameUpsampler
{
	private const int Length = 20;
	private const int Center = 9;

	private static readonly float[] OneThird = BuildFilter( 1f / 3f );
	private static readonly float[] TwoThirds = BuildFilter( 2f / 3f );

	private readonly float[] _history = new float[Length];
	private int _phase;

	public void Process( ReadOnlySpan<float> source, Span<float> target )
	{
		int at = 0;
		for ( int i = 0; i < target.Length; i++ )
		{
			switch ( _phase )
			{
				case 0:
					Push( source[at++] );
					target[i] = _history[Center];
					break;
				case 1:
					target[i] = Filter( TwoThirds );
					break;
				default:
					Push( source[at++] );
					target[i] = Filter( OneThird );
					break;
			}

			_phase = (_phase + 1) % 3;
		}
	}

	private void Push( float sample )
	{
		Array.Copy( _history, 1, _history, 0, Length - 1 );
		_history[Length - 1] = sample;
	}

	private float Filter( float[] weights )
	{
		float sum = 0f;
		for ( int i = 0; i < Length; i++ )
			sum += weights[i] * _history[i];
		return sum;
	}

	private static float[] BuildFilter( float offset )
	{
		float[] weights = new float[Length];
		for ( int i = 0; i < Length; i++ )
		{
			float x = Center - i + offset;
			float turn = 2f * MathF.PI * (x / Length + 0.5f);
			float window = 0.41f - 0.5f * MathF.Cos( turn ) + 0.09f * MathF.Cos( 2f * turn );
			weights[i] = MathF.Sin( MathF.PI * x ) / (MathF.PI * x) * window;
		}

		return weights;
	}
}
