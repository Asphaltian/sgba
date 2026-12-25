namespace Emulotl.Switch;

public sealed class DelayEffect( GuestMemory memory, RendererLayout layout ) : ChannelEffect( memory, EffectKind.Delay, !layout.HasDeviceChannelOrder )
{
	private const float Headroom = 64f;
	private const float FeedbackLimit = 0.98f;
	private const float LowPassLimit = 0.95f;
	private const int CenterChannel = 3;
	private const int Silent = MaximumChannels;

	private static readonly int[] PairFirst = [1, 0];
	private static readonly int[] PairSecond = [Silent, Silent];
	private static readonly int[] QuadFirst = [1, 0, 0, 1];
	private static readonly int[] QuadSecond = [2, 3, 3, 2];
	private static readonly int[] SurroundFirst = [2, 2, 0, Silent, 0, 1];
	private static readonly int[] SurroundSecond = [4, 5, 1, Silent, 5, 4];
	private static readonly int[] Alone = [Silent];

	private readonly DelayLine[] _lines = new DelayLine[MaximumChannels];
	private readonly float[] _lowPassed = new float[MaximumChannels];
	private readonly float[] _delayed = new float[MaximumChannels + 1];
	private readonly float[] _loopGains = new float[MaximumChannels];
	private float _crossGain;
	private float _lowPassKeep;
	private int _lineCount;

	protected override int StatusOffset => 52;

	protected override void Create()
	{
		int rate = (int)((uint)ReadInteger( 24 ) >> 14) / Milliseconds;
		_lineCount = ChannelCount;
		for ( int i = 0; i < _lineCount; i++ )
		{
			_lines[i] = new DelayLine( rate, ReadInteger( 16 ) );
			_lines[i].SetTime( ReadInteger( 20 ) );
		}

		Array.Clear( _lowPassed );
	}

	protected override void Configure()
	{
		float loop = ReadFixed( 32 );
		float spread = ReadFixed( 44 );
		float limited = loop * FeedbackLimit;
		_crossGain = spread * limited * (ChannelCount > 2 ? 0.5f : 1f);
		_lowPassKeep = LowPassLimit * ReadFixed( 48 );
		for ( int i = 0; i < _loopGains.Length; i++ )
			_loopGains[i] = ChannelCount == 1 || i == CenterChannel && ChannelCount == MaximumChannels ? loop : (1f - spread) * limited;
	}

	protected override void Render( float[][] inputs, float[][] outputs )
	{
		float inputGain = ReadFixed( 28 );
		float outputGain = ReadFixed( 36 );
		float dryGain = ReadFixed( 40 );
		int channels = Math.Min( ChannelCount, _lineCount );
		(int[] firsts, int[] seconds) = channels switch
		{
			1 => (Alone, Alone),
			2 => (PairFirst, PairSecond),
			4 => (QuadFirst, QuadSecond),
			_ => (SurroundFirst, SurroundSecond),
		};

		for ( int i = 0; i < inputs[0].Length; i++ )
		{
			for ( int channel = 0; channel < channels; channel++ )
				_delayed[channel] = _lines[channel].Read();

			for ( int channel = 0; channel < channels; channel++ )
			{
				float input = inputs[channel][i] * Headroom;
				float delayed = _delayed[channel];
				float looped = delayed * _loopGains[channel] + (_delayed[firsts[channel]] + _delayed[seconds[channel]]) * _crossGain + input * inputGain;
				float lowPassed = _lowPassKeep * _lowPassed[channel] + looped * (1f - _lowPassKeep);
				_lowPassed[channel] = lowPassed;
				_lines[channel].Update( lowPassed );
				outputs[channel][i] = (input * dryGain + delayed * outputGain) / Headroom;
			}
		}
	}
}
