namespace Emulotl.Switch;

public sealed class RoomReverbEffect( GuestMemory memory, RendererLayout layout ) : ChannelEffect( memory, EffectKind.RoomReverb, layout.HasDeviceChannelOrder )
{
	private const int LineCount = 4;
	private const int EarlyCount = 20;
	private const int CenterChannel = 4;
	private const int LowChannel = 5;
	private const float CenterTime = 5f;
	private const float LongestDelay = 400f;

	private static readonly float[] ShortestTimes = [5f, 6f, 13f, 14f];
	private static readonly float[] LongestTimes = [45.704f, 82.782f, 149.94f, 271.58f];
	private static readonly float[] FirstDiffuserTimes = [17f, 13f, 9f, 7f];
	private static readonly float[] SecondDiffuserTimes = [19f, 11f, 10f, 6f];

	private static readonly float[] EarlyTimes =
	[
		0.017136f, 0.059154f, 0.16173f, 0.39019f, 0.42526f, 0.45541f, 0.68974f, 0.74591f, 0.83384f, 0.8595f,
		0f, 0.075024f, 0.16879f, 0.2999f, 0.33744f, 0.3719f, 0.59901f, 0.71674f, 0.81786f, 0.85166f,
	];

	private static readonly float[] EarlyGains =
	[
		0.67096f, 0.61027f, 1f, 0.35680f, 0.68361f, 0.65978f, 0.51939f, 0.24712f, 0.45945f, 0.45021f,
		0.64196f, 0.54879f, 0.92925f, 0.38270f, 0.72867f, 0.69794f, 0.5464f, 0.24563f, 0.45214f, 0.44042f,
	];

	private static readonly int[] MonoEarly = new int[EarlyCount];
	private static readonly int[] StereoEarly = [0, 0, 0, 1, 1, 1, 1, 0, 0, 0, 1, 1, 1, 0, 0, 0, 0, 1, 1, 1];
	private static readonly int[] QuadEarly = [0, 0, 0, 1, 1, 1, 1, 2, 2, 2, 1, 1, 1, 0, 0, 0, 0, 3, 3, 3];
	private static readonly int[] SurroundEarly = [4, 5, 0, 5, 0, 5, 1, 5, 1, 5, 1, 5, 1, 5, 2, 5, 2, 5, 2, 5];

	private readonly SlidingDelayLine[] _lines = new SlidingDelayLine[LineCount];
	private readonly SlidingDelayLine[] _firstDiffusers = new SlidingDelayLine[LineCount];
	private readonly SlidingDelayLine[] _secondDiffusers = new SlidingDelayLine[LineCount];
	private readonly float[] _directGains = new float[LineCount];
	private readonly float[] _inputGains = new float[LineCount];
	private readonly float[] _outputGains = new float[LineCount];
	private readonly float[] _kept = new float[LineCount];
	private readonly float[] _decayed = new float[LineCount];
	private readonly float[] _fed = new float[LineCount];
	private readonly int[] _earlyDistances = new int[EarlyCount];
	private readonly float[] _sums = new float[MaximumChannels];
	private SlidingDelayLine _before;
	private SlidingDelayLine _center;
	private int _lateDistance;
	private float _earlyGain;
	private float _lateGain;
	private float _darkKept;
	private float _keptInput;
	private float _diffusion;

	protected override int StatusOffset => 72;
	private int SampleRate => ReadInteger( 20 );
	private int Rate => SampleRate / Milliseconds;

	protected override void Create()
	{
		for ( int i = 0; i < LineCount; i++ )
		{
			_lines[i] = new SlidingDelayLine( Rate, LongestTimes[i] );
			_firstDiffusers[i] = new SlidingDelayLine( Rate, FirstDiffuserTimes[i] );
			_secondDiffusers[i] = new SlidingDelayLine( Rate, SecondDiffuserTimes[i] );
		}

		_before = new SlidingDelayLine( Rate, LongestDelay );
		_center = new SlidingDelayLine( Rate, CenterTime );
	}

	protected override void Configure()
	{
		const float HighestGain = 5000f;
		const float GainUnit = 2000f;
		float room = ReadFloat( 40 );
		float reflectionDelay = ReadFloat( 56 );
		float lateDelay = ReadFloat( 60 );
		_earlyGain = SampleMath.PowerOfTen( MathF.Min( room + ReadFloat( 44 ), HighestGain ) / GainUnit );
		_lateGain = SampleMath.PowerOfTen( MathF.Min( room + ReadFloat( 48 ), HighestGain ) / GainUnit );
		_darkKept = FindDarkness( SampleMath.PowerOfTen( ReadFloat( 24 ) / GainUnit ) );
		_keptInput = 0f;
		_lateDistance = Math.Min( DelayLine.CountSamples( Rate, Milliseconds * (reflectionDelay + lateDelay) ), _before.Capacity );
		_diffusion = 0.6f * ReadFloat( 52 ) * 0.01f;
		for ( int i = 0; i < LineCount; i++ )
			ConfigureLine( i );
		for ( int i = 0; i < EarlyCount; i++ )
		{
			float time = reflectionDelay * Milliseconds + EarlyTimes[i] * Milliseconds * (lateDelay * 0.9998f + 0.02f);
			_earlyDistances[i] = Math.Min( DelayLine.CountSamples( Rate, time ), _before.Capacity );
		}
	}

	private float FindDarkness( float highGain )
	{
		if ( highGain >= 1f )
			return 0f;

		float missing = 1f - highGain;
		float middle = 2f - 2f * highGain * MathF.Cos( ToRadians( 256f * ReadFloat( 28 ) / SampleRate ) );
		return (middle - MathF.Sqrt( middle * middle - 4f * missing * missing )) / (2f * missing);
	}

	private void ConfigureLine( int line )
	{
		const float FeedbackScale = 0.7071f;
		_lines[line].SetTime( ShortestTimes[line] + ReadFloat( 64 ) / 100f * (LongestTimes[line] - ShortestTimes[line]) );
		int length = _lines[line].Length + _firstDiffusers[line].Length + _secondDiffusers[line].Length;
		float decay = -60f * length / (ReadFloat( 32 ) * SampleRate);
		float highDecay = decay / ReadFloat( 36 );
		float angle = ToRadians( 64f * ReadFloat( 28 ) / SampleRate );
		float cotangent = MathF.Cos( angle ) / MathF.Sin( angle );
		float slope = SampleMath.PowerOfTen( (highDecay - decay) / 40f );
		float gain = SampleMath.PowerOfTen( (highDecay + decay) / 40f ) * FeedbackScale;
		_directGains[line] = gain * (slope * cotangent + 1f) / (cotangent + slope);
		_inputGains[line] = gain * (1f - slope * cotangent) / (cotangent + slope);
		_outputGains[line] = (cotangent - slope) / (cotangent + slope);
		_kept[line] = 0f;
	}

	private static float ToRadians( float degrees ) => degrees * MathF.PI / 180f;

	protected override void Render( float[][] inputs, float[][] outputs )
	{
		int channels = ChannelCount;
		bool isSurround = channels == MaximumChannels;
		int[] early = channels switch
		{
			1 => MonoEarly,
			2 => StereoEarly,
			4 => QuadEarly,
			_ => SurroundEarly,
		};
		float earlyScale = isSurround ? 2f * _earlyGain : _earlyGain;
		float dryGain = ReadFloat( 68 );

		for ( int i = 0; i < inputs[0].Length; i++ )
		{
			Array.Clear( _sums );
			float entering = _before.ReadBack( _lateDistance + 1 ) * _lateGain;
			for ( int tap = 0; tap < EarlyCount; tap++ )
				_sums[early[tap]] += _before.ReadBack( _earlyDistances[tap] + 1 ) * EarlyGains[tap];

			float total = 0f;
			for ( int channel = 0; channel < channels; channel++ )
			{
				float input = inputs[channel][i];
				total += input;
				_sums[channel] = _sums[channel] * earlyScale + input * dryGain;
			}

			_keptInput = total * (1f - _darkKept) + _keptInput * _darkKept;
			_before.Update( _keptInput );
			FeedLines( entering );
			for ( int channel = 0; channel < Math.Min( channels, LineCount ); channel++ )
				outputs[channel][i] = _sums[channel] + _fed[channel];
			if ( channels == 1 )
				outputs[0][i] += _fed[1];
			if ( !isSurround )
				continue;

			outputs[LowChannel][i] = _sums[LowChannel] + _fed[3];
			outputs[CenterChannel][i] += _sums[CenterChannel] + _center.Update( (_fed[2] - _fed[3]) * 0.5f );
		}
	}

	private void FeedLines( float entering )
	{
		for ( int line = 0; line < LineCount; line++ )
		{
			float delayed = _lines[line].Read();
			float value = delayed * _directGains[line] + _kept[line];
			_kept[line] = delayed * _inputGains[line] + value * _outputGains[line];
			_decayed[line] = value;
		}

		_fed[0] = _decayed[2] + _decayed[1];
		_fed[1] = -_decayed[0] - _decayed[3];
		_fed[2] = _decayed[0] - _decayed[3];
		_fed[3] = _decayed[1] - _decayed[2];
		for ( int line = 0; line < LineCount; line++ )
		{
			float diffused = _firstDiffusers[line].Diffuse( entering + _fed[line], _diffusion );
			_fed[line] = _secondDiffusers[line].Diffuse( diffused, _diffusion * -0.9f );
			_lines[line].Update( _fed[line] );
		}
	}
}
