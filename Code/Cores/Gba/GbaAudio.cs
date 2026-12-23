namespace Emulotl.Gba;

public partial class GbaAudio : IAudioOutput
{
	public Gba Gba { get; }

	public const int SampleRate = 44100;
	public const int SamplesPerFrame = 744;

	private const int MaxSamples = 16;
	private const int CyclesPerSampleEvent = 0x400;
	private const int CyclesPerFrameEvent = TimingFactor * 0x2000;
	private const int FifoSize = 8;
	private const int FifoA = 0x0A0;
	private const int FifoB = 0x0A4;

	public short[] OutputBuffer { get; } = new short[SamplesPerFrame * 2];
	public int SamplesWritten { get; set; }

	int IAudioOutput.SampleRate => SampleRate;
	int IAudioOutput.Channels => 2;
	int IAudioOutput.SamplesPerFrame => SamplesPerFrame;

	private readonly GbaTimingEvent _sampleEvent;
	private readonly GbaTimingEvent _frameEvent;
	private readonly AudioResampler _resampler = new( 0x4000, SampleRate );

	private sealed class Fifo
	{
		public readonly uint[] Buffer = new uint[FifoSize];
		public readonly sbyte[] Samples = new sbyte[MaxSamples];
		public int Write;
		public int Read;
		public uint InternalSample;
		public int InternalRemaining;
		public int DmaSource;

		public int Count => Write >= Read ? Write - Read : FifoSize - Read + Write;
	}

	private readonly Fifo _fifoA = new();
	private readonly Fifo _fifoB = new();
	private readonly short[] _currentSamples = new short[MaxSamples * 2];
	private long _lastSample;
	private int _sampleIndex;
	private int _sampleInterval;
	private ushort _soundBias;

	public bool Enable { get; private set; }

	private int _volume;
	private bool _volumeChA;
	private bool _volumeChB;
	private bool _chARight;
	private bool _chALeft;
	private bool _chATimer;
	private bool _chBRight;
	private bool _chBLeft;
	private bool _chBTimer;

	private int Resolution => _soundBias >> 14;

	public GbaAudio( Gba gba )
	{
		Gba = gba;
		_frameEvent = new GbaTimingEvent( OnFrameEvent, 0x10, "audio-frame" );
		_sampleEvent = new GbaTimingEvent( OnSampleEvent, 0x18, "audio-sample" );
	}

	public void Reset()
	{
		SamplesWritten = 0;
		ResetPsg();
		Gba.Timing.ScheduleIn( _frameEvent, 0 );
		Gba.Timing.ScheduleIn( _sampleEvent, 0 );

		ResetFifo( _fifoA, 1 );
		ResetFifo( _fifoB, 2 );
		Array.Clear( _currentSamples );

		_volume = 0;
		_volumeChA = _volumeChB = false;
		_chARight = _chALeft = _chATimer = false;
		_chBRight = _chBLeft = _chBTimer = false;
		_lastSample = Gba.Timing.Now;
		_sampleIndex = 0;
		Enable = false;

		_soundBias = 0x200;
		SetSampleInterval( 0x200 );
		_resampler.Clear();
	}

	private static void ResetFifo( Fifo fifo, int dmaSource )
	{
		Array.Clear( fifo.Buffer );
		Array.Clear( fifo.Samples );
		fifo.Write = fifo.Read = 0;
		fifo.InternalSample = 0;
		fifo.InternalRemaining = 0;
		fifo.DmaSource = dmaSource;
	}

	private void SetSampleInterval( int interval )
	{
		_sampleInterval = interval;
		_resampler.SourceRate = (double)GbaConstants.Arm7TdmiFrequency / interval;
	}

	public void BeginFrame()
	{
		SamplesWritten = 0;
	}

	public uint WriteFifo( uint offset, uint value )
	{
		Fifo fifo = offset == FifoA ? _fifoA : _fifoB;
		fifo.Buffer[fifo.Write] = value;
		fifo.Write = (fifo.Write + 1) & (FifoSize - 1);
		return fifo.Buffer[fifo.Write];
	}

	public void SetFifoDmaSource( uint dest, int channel )
	{
		if ( dest == (GbaConstants.IoBase | FifoA) )
			_fifoA.DmaSource = channel;
		else if ( dest == (GbaConstants.IoBase | FifoB) )
			_fifoB.DmaSource = channel;
		else
			EmuLog.Write( LogCategory.Audio, LogLevel.GameError, "Invalid FIFO destination: 0x{0:X8}", dest );
	}

	public void OnTimerOverflow( int timer, long cyclesLate )
	{
		if ( !Enable )
			return;

		if ( (_chALeft || _chARight) && (_chATimer ? 1 : 0) == timer )
			SampleFifo( _fifoA, cyclesLate );

		if ( (_chBLeft || _chBRight) && (_chBTimer ? 1 : 0) == timer )
			SampleFifo( _fifoB, cyclesLate );
	}

	private void SampleFifo( Fifo fifo, long cyclesLate )
	{
		int count = fifo.Count;
		if ( FifoSize - count > 4 && fifo.DmaSource > 0 )
			Gba.Dma.RunFifo( fifo.DmaSource, cyclesLate );

		if ( fifo.InternalRemaining == 0 && count > 0 )
		{
			fifo.InternalSample = fifo.Buffer[fifo.Read];
			fifo.InternalRemaining = 4;
			fifo.Read = (fifo.Read + 1) & (FifoSize - 1);
		}

		int bits = 2 << Resolution;
		int shift = 9 - Resolution;
		int until = (int)(_sampleEvent.When - Gba.Timing.Now) - 1;
		until = Math.Min( (until + (1 << shift)) >> shift, bits );
		for ( int i = bits - until; i < bits; i++ )
			fifo.Samples[i] = (sbyte)fifo.InternalSample;

		if ( fifo.InternalRemaining > 0 )
		{
			fifo.InternalSample >>= 8;
			fifo.InternalRemaining--;
		}
	}

	private void Sample( long timestamp )
	{
		timestamp -= _lastSample;
		timestamp -= _sampleIndex * _sampleInterval;

		int maxSample = 2 << Resolution;
		int sample = _sampleIndex;
		for ( ; timestamp >= _sampleInterval && sample < maxSample; sample++, timestamp -= _sampleInterval )
		{
			RunPsg( sample * _sampleInterval + _lastSample, 0xF );
			SamplePsg( out short left, out short right );

			int psgShift = 4 - _volume;
			left >>= psgShift;
			right >>= psgShift;

			int sampleA = (_fifoA.Samples[sample] << 2) >> (_volumeChA ? 0 : 1);
			int sampleB = (_fifoB.Samples[sample] << 2) >> (_volumeChB ? 0 : 1);
			if ( _chALeft ) left += (short)sampleA;
			if ( _chARight ) right += (short)sampleA;
			if ( _chBLeft ) left += (short)sampleB;
			if ( _chBRight ) right += (short)sampleB;

			_currentSamples[sample * 2] = ApplyBias( left );
			_currentSamples[sample * 2 + 1] = ApplyBias( right );
		}

		_sampleIndex = sample;
		if ( sample == maxSample )
		{
			_lastSample += CyclesPerSampleEvent;
			_sampleIndex = 0;
		}
	}

	private short ApplyBias( int sample )
	{
		int bias = _soundBias & 0x3FF;
		return (short)((Math.Clamp( sample + bias, 0, 0x3FF ) - bias) * 48);
	}

	private void OnSampleEvent( long late )
	{
		Sample( Gba.Timing.Now - late );

		int samples = 2 << Resolution;
		Array.Fill( _fifoA.Samples, _fifoA.Samples[samples - 1] );
		Array.Fill( _fifoB.Samples, _fifoB.Samples[samples - 1] );

		for ( int i = 0; i < samples; i++ )
			_resampler.Write( _currentSamples[i * 2], _currentSamples[i * 2 + 1] );
		SamplesWritten += _resampler.Process( OutputBuffer.AsSpan( SamplesWritten * 2 ) );

		Gba.Timing.ScheduleIn( _sampleEvent, CyclesPerSampleEvent - late );
	}

	private void OnFrameEvent( long late )
	{
		Sample( Gba.Timing.Now );
		Gba.Timing.ScheduleIn( _frameEvent, CyclesPerFrameEvent - late );
		UpdateFrame();
	}
}
