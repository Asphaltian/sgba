namespace Emulotl.Switch;

public sealed class ReverbEffect( GuestMemory memory, RendererLayout layout ) : ChannelEffect( memory, EffectKind.Reverb, layout.HasDeviceChannelOrder )
{
	private const float Headroom = 64f;
	private const int LineCount = 4;
	private const int EarlyCount = 10;
	private const int ModeCount = 5;
	private const int LongestMode = ModeCount - 1;
	private const int LowChannel = 5;
	private const int CenterChannel = 4;
	private const float CenterTime = 5f;

	private static readonly float[] LineTimes =
	[
		53.953247f, 79.192566f, 116.238770f, 130.615295f,
		53.953247f, 79.192566f, 116.238770f, 170.615295f,
		5f, 10f, 5f, 10f,
		47.03f, 71f, 103f, 170f,
		53.953247f, 79.192566f, 116.238770f, 170.615295f,
	];

	private static readonly float[] DiffuserTimes =
	[
		7f, 9f, 13f, 17f,
		7f, 9f, 13f, 17f,
		1f, 1f, 1f, 1f,
		7f, 7f, 13f, 9f,
		7f, 9f, 13f, 17f,
	];

	private static readonly float[] EarlyTimes = [0f, 3.5f, 2.8f, 3.9f, 2.7f, 13.4f, 7.9f, 8.4f, 9.9f, 12f];
	private static readonly float[] EarlyGains = [0.70f, 0.68f, 0.70f, 0.68f, 0.70f, 0.68f, 0.70f, 0.68f, 0.68f, 0.68f];
	private static readonly float[] LateTimes = [12.5f, 40f, 50f, 50f, 0f];

	private static readonly int[] MonoEarly = [0, 0, 0, 0, 0, 0, 0, 0, 0, 0];
	private static readonly int[] StereoEarly = [0, 0, 1, 1, 0, 1, 0, 0, 1, 1];
	private static readonly int[] QuadEarly = [0, 0, 1, 1, 0, 1, 2, 2, 3, 3];
	private static readonly int[] SurroundEarly = [0, 0, 1, 1, 4, 4, 2, 2, 3, 3];
	private static readonly int[] MonoLate = [0, 0, 0, 0];
	private static readonly int[] StereoLate = [0, 1, 0, 1];
	private static readonly int[] SpreadLate = [0, 1, 2, 3];

	private readonly DelayLine[] _lines = new DelayLine[LineCount];
	private readonly DelayLine[] _diffusers = new DelayLine[LineCount];
	private readonly float[] _directGains = new float[LineCount];
	private readonly float[] _keptGains = new float[LineCount];
	private readonly float[] _kept = new float[LineCount];
	private readonly float[] _fed = new float[LineCount];
	private readonly int[] _earlyDistances = new int[EarlyCount];
	private readonly float[] _earlyGains = new float[EarlyCount];
	private readonly float[] _sums = new float[MaximumChannels];
	private DelayLine _before;
	private DelayLine _center;
	private int _lateDistance;
	private float _diffusion;

	protected override int StatusOffset => 64;
	private int Rate => ReadInteger( 16 ) >> 14;

	protected override void Create()
	{
		for ( int i = 0; i < LineCount; i++ )
		{
			_lines[i] = new DelayLine( Rate, LineTimes[LongestMode * LineCount + i] );
			_diffusers[i] = new DelayLine( Rate, DiffuserTimes[LongestMode * LineCount + i] );
		}

		_before = new DelayLine( Rate, layout.HasLongDelay ? 350f : 150f );
		_center = new DelayLine( Rate, CenterTime );
	}

	protected override void Configure()
	{
		int earlyMode = Math.Clamp( ReadInteger( 20 ), 0, ModeCount - 1 );
		int lateMode = Math.Clamp( ReadInteger( 32 ), 0, ModeCount - 1 );
		float before = ReadFixed( 28 );
		ConfigureEarly( earlyMode, before );
		_lateDistance = Math.Min( DelayLine.CountSamples( Rate, LateTimes[earlyMode] + before ), _before.Capacity );
		_diffusion = 0.6f * (1f - ReadFixed( 48 ));
		for ( int i = 0; i < LineCount; i++ )
		{
			_lines[i].SetTime( LineTimes[lateMode * LineCount + i] );
			_diffusers[i].SetTime( DiffuserTimes[lateMode * LineCount + i] );
			ConfigureDecay( i );
		}
	}

	private void ConfigureEarly( int mode, float before )
	{
		float gain = ReadFixed( 24 );
		for ( int i = 0; i < EarlyCount; i++ )
		{
			_earlyDistances[i] = Math.Min( DelayLine.CountSamples( Rate, EarlyTimes[i] + before ), _before.Capacity ) + 1;
			_earlyGains[i] = EarlyGains[i] * gain;
		}

		if ( ChannelCount != 2 )
			return;

		_earlyGains[4] *= 0.5f;
		_earlyGains[5] *= 0.5f;
	}

	private void ConfigureDecay( int line )
	{
		const float EvenRatio = 0.995f;
		const float FeedbackScale = 0.7071f;
		float decay = -3f * (_diffusers[line].Length + _lines[line].Length) / (ReadFixed( 40 ) * Rate);
		float ratio = ReadFixed( 44 );
		float kept = 0f;
		if ( ratio < EvenRatio )
		{
			float cosine = MathF.Cos( 1280f / Rate * MathF.PI / 180f );
			float high = SampleMath.PowerOfTen( (1f / ratio - 1f) * 2f / 100f * (decay / 10f) );
			float missing = 1f - high;
			float middle = 2f - high * 2f * cosine;
			kept = (middle - MathF.Sqrt( middle * middle - missing * missing * 4f )) / (missing * 2f);
		}

		_directGains[line] = SampleMath.PowerOfTen( decay / 1000f ) * (1f - kept) * FeedbackScale;
		_keptGains[line] = kept;
		_kept[line] = 0f;
	}

	protected override void Render( float[][] inputs, float[][] outputs )
	{
		int channels = ChannelCount;
		bool isSurround = channels == MaximumChannels;
		(int[] early, int[] late) = channels switch
		{
			1 => (MonoEarly, MonoLate),
			2 => (StereoEarly, StereoLate),
			4 => (QuadEarly, SpreadLate),
			_ => (SurroundEarly, SpreadLate),
		};
		float lateGain = ReadFixed( 36 );
		float inputGain = ReadFixed( 52 );
		float outputGain = ReadFixed( 56 );
		float dryGain = ReadFixed( 60 );

		for ( int i = 0; i < inputs[0].Length; i++ )
		{
			Array.Clear( _sums );
			for ( int tap = 0; tap < EarlyCount; tap++ )
			{
				float reflected = _before.ReadBack( _earlyDistances[tap] ) * _earlyGains[tap];
				_sums[early[tap]] += reflected;
				if ( isSurround )
					_sums[LowChannel] += reflected;
			}

			if ( isSurround )
				_sums[LowChannel] *= 0.2f;

			float total = 0f;
			for ( int channel = 0; channel < channels; channel++ )
				total += inputs[channel][i] * Headroom * inputGain;
			_before.Update( total );

			float entering = _before.ReadBack( Math.Min( _lateDistance, _before.Length - 1 ) - 1 ) * lateGain;
			for ( int line = 0; line < LineCount; line++ )
				_kept[line] = _lines[line].Read() * _directGains[line] + _kept[line] * _keptGains[line];

			_fed[0] = _kept[2] + _kept[1];
			_fed[1] = -_kept[0] - _kept[3];
			_fed[2] = _kept[0] - _kept[3];
			_fed[3] = _kept[1] - _kept[2];
			for ( int line = 0; line < LineCount; line++ )
			{
				_fed[line] = _diffusers[line].Diffuse( _fed[line] + entering, _diffusion );
				_lines[line].Update( _fed[line] );
				_sums[late[line]] += _fed[line];
			}

			if ( isSurround )
			{
				_sums[LowChannel] += _fed[3];
				_sums[CenterChannel] += _center.Update( (_fed[2] - _fed[3]) * 0.5f );
			}

			for ( int channel = 0; channel < channels; channel++ )
				outputs[channel][i] = (_sums[channel] * outputGain + inputs[channel][i] * Headroom * dryGain) / Headroom;
		}
	}
}
