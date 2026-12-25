namespace Emulotl.Switch;

public sealed class AudioMixer : IAudioOutput
{
	public const int Rate = 48_000;
	public const int TickSamples = 240;
	public const int FrameSamples = TickSamples * TicksPerFrame;

	private const long TickCycles = Kernel.CyclesPerSecond * TickSamples / Rate;
	private const int ChannelCount = 2;
	private const int TicksPerFrame = 4;

	private readonly Kernel _kernel;
	private readonly KernelTimer _timer;
	private readonly List<IAudioSource> _sources = new();
	private readonly int[] _mixed = new int[TickSamples * ChannelCount];

	public int SampleRate => Rate;
	public int Channels => ChannelCount;
	public int SamplesPerFrame => FrameSamples;
	public short[] OutputBuffer { get; } = new short[FrameSamples * ChannelCount];
	public int SamplesWritten { get; set; }
	public float Volume { get; set; } = 1f;

	public AudioMixer( Kernel kernel )
	{
		_kernel = kernel;
		_timer = new KernelTimer( Tick );
		_kernel.Schedule( _timer, TickCycles );
	}

	public void Add( IAudioSource source ) => _sources.Add( source );

	public void Remove( IAudioSource source ) => _sources.Remove( source );

	private void Tick()
	{
		_kernel.Schedule( _timer, TickCycles );
		Array.Clear( _mixed );
		foreach ( IAudioSource source in _sources )
			source.Mix( _mixed );

		int start = SamplesWritten * ChannelCount;
		if ( start + _mixed.Length > OutputBuffer.Length )
			return;

		for ( int i = 0; i < _mixed.Length; i++ )
			OutputBuffer[start + i] = (short)Math.Clamp( _mixed[i] * Volume, short.MinValue, short.MaxValue );
		SamplesWritten += TickSamples;
	}
}
