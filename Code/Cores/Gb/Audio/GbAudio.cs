namespace Emulotl.Gb;

public sealed class GbAudio : IAudioOutput
{
	public const int SampleRate = 44100;
	public const int SamplesPerFrame = 800;

	private const int MaxCycles = (Gb.ClockRate / 2 + SampleRate - 1) / SampleRate;
	private const uint Fraction = (uint)(SampleRate * 2.0 / Gb.ClockRate * GbMixer.OneSample + 0.5);
	private const int PowerBit = 0x80;

	private enum SkippedTick
	{
		None,
		Next,
		Last
	}

	private static readonly byte[] ReadMasks =
	[
		0x80, 0x3F, 0x00, 0xFF, 0xBF,
		0xFF, 0x3F, 0x00, 0xFF, 0xBF,
		0x7F, 0xFF, 0x9F, 0xFF, 0xBF,
		0xFF, 0xFF, 0x00, 0x00, 0xBF,
		0x00, 0x00, 0x70
	];

	private readonly Gb _gb;
	private readonly GbMixer _mixer;
	private readonly PulseChannel _pulse1;
	private readonly PulseChannel _pulse2;
	private readonly PulseSweep _sweep;
	private readonly WaveChannel _wave;
	private readonly NoiseChannel _noise;
	private readonly byte[] _levels = new byte[GbMixer.ChannelCount];
	private bool _isOn;
	private int _cycles;
	private int _sampleCycles;
	private int _cyclesSinceSample;
	private uint _sampleFraction;
	private int _halfClock;
	private int _sequence;
	private SkippedTick _skippedTick;
	private bool _hasEnvelopeTick;

	public GbAudio( Gb gb )
	{
		_gb = gb;
		_mixer = new GbMixer( gb );
		_pulse1 = new PulseChannel( gb, this, 0 );
		_pulse2 = new PulseChannel( gb, this, 1 );
		_sweep = new PulseSweep( gb, this, _pulse1 );
		_wave = new WaveChannel( gb, this );
		_noise = new NoiseChannel( gb, this );
	}

	public short[] OutputBuffer { get; } = new short[SamplesPerFrame * 2];
	public int SamplesWritten { get; set; }
	public int HalfClock => _halfClock;

	int IAudioOutput.SampleRate => SampleRate;
	int IAudioOutput.Channels => 2;
	int IAudioOutput.SamplesPerFrame => SamplesPerFrame;

	private bool IsLengthTickDue => (_sequence & 1) != 0;

	public void Reset()
	{
		Clear();
		_mixer.Reset();
		Array.Clear( _levels );
		_cycles = _sampleCycles = _cyclesSinceSample = 0;
		_sampleFraction = 0;
		SamplesWritten = 0;
	}

	public void BeginFrame() => SamplesWritten = 0;

	public void Tick()
	{
		_cycles += _gb.IsDoubleSpeed ? 1 : 2;
		_sampleCycles += SampleRate * (_gb.IsDoubleSpeed ? 2 : 4);
	}

	public void TickStopped()
	{
		int cycles = _cycles;
		Tick();
		if ( !_gb.IsColor )
			_cycles = cycles;
	}

	public void Run( bool isForced )
	{
		int left = _cycles;
		_cycles = 0;
		while ( left > 0 && (isForced || IsRunDue( left )) )
		{
			int room = MaxCycles - _cyclesSinceSample;
			if ( room == 0 )
				RenderIfDue();
			int cycles = room > 0 ? Math.Min( left, room ) : left;
			left -= cycles;
			Process( cycles );
		}

		if ( left == 0 )
			while ( RenderIfDue() ) ;
		_cycles += left;
	}

	public bool IsDacEnabled( int channel ) => channel switch
	{
		0 => (_gb.Io[Register.NR12] & 0xF8) != 0,
		1 => (_gb.Io[Register.NR22] & 0xF8) != 0,
		2 => _wave.IsDacEnabled,
		_ => (_gb.Io[Register.NR42] & 0xF8) != 0
	};

	public void UpdateSample( int channel, byte level, int offset )
	{
		if ( level == 0 && _levels[channel] == 0 )
			return;

		if ( IsDacEnabled( channel ) )
			_levels[channel] = level;
		_mixer.Update( channel, _levels[channel], _sampleFraction + (uint)offset * Fraction );
	}

	public byte ReadLevels( int channel )
	{
		Run( true );
		int first = IsActive( channel ) ? _levels[channel] : 0;
		int second = IsActive( channel + 1 ) ? _levels[channel + 1] : 0;
		return (byte)(second << 4 | first);
	}

	public byte Read( int register )
	{
		Run( true );
		if ( register == Register.NR52 )
			return ReadStatus();
		if ( register >= Register.WaveStart )
			return _wave.ReadMemory( register );

		int index = register - Register.NR10;
		return index < ReadMasks.Length ? (byte)(_gb.Io[register] | ReadMasks[index]) : (byte)0xFF;
	}

	public void Write( int register, byte value )
	{
		Run( true );
		if ( register >= Register.WaveStart )
		{
			_wave.WriteMemory( register, value );
			return;
		}

		if ( register == Register.NR52 )
		{
			WritePower( value );
			return;
		}

		if ( !_isOn && (_gb.IsColor || !IsLengthRegister( register )) )
			return;

		bool reconnects = !_gb.IsColor && IsDacRegister( register ) && !HasEnabledDac();
		WriteChannels( register, value );
		if ( !_isOn && register is Register.NR11 or Register.NR21 )
			value &= 0x3F;
		_gb.Io[register] = value;

		if ( register is Register.NR50 or Register.NR51 )
			RefreshMixer();
		if ( reconnects )
			ConnectDacs();
	}

	public void AdvanceSequencer()
	{
		Run( true );
		if ( !_isOn )
			return;

		if ( _skippedTick == SkippedTick.Next )
		{
			_skippedTick = SkippedTick.Last;
			return;
		}

		if ( _skippedTick == SkippedTick.Last )
			_skippedTick = SkippedTick.None;
		else
			_sequence = _sequence + 1 & 7;

		if ( _sequence == 7 )
			CountDownEnvelopes();
		if ( _gb.IsDoubleSpeed )
			_hasEnvelopeTick = true;
		else
			TickChannelEnvelopes();

		if ( IsLengthTickDue )
			TickLengths();
		if ( (_sequence & 3) == 3 )
			_sweep.Tick();
	}

	public void TickEnvelopes()
	{
		if ( !_hasEnvelopeTick )
			return;

		_hasEnvelopeTick = false;
		if ( !_isOn )
			return;

		Run( true );
		TickChannelEnvelopes();
	}

	public void PrepareEnvelopes()
	{
		Run( true );
		if ( !_isOn )
			return;

		_pulse1.PrepareEnvelope();
		_pulse2.PrepareEnvelope();
		_noise.PrepareEnvelope();
	}

	public void DoSavestate( Savestate file )
	{
		int skippedTick = (int)_skippedTick;
		file.Section( "AUDI" );
		file.VarArray( _levels );
		file.Var( ref _isOn );
		file.Var( ref _cycles );
		file.Var( ref _sampleCycles );
		file.Var( ref _cyclesSinceSample );
		file.Var( ref _sampleFraction );
		file.Var( ref _halfClock );
		file.Var( ref _sequence );
		file.Var( ref skippedTick );
		file.Var( ref _hasEnvelopeTick );
		_skippedTick = (SkippedTick)skippedTick;
		_pulse1.DoSavestate( file );
		_pulse2.DoSavestate( file );
		_sweep.DoSavestate( file );
		_wave.DoSavestate( file );
		_noise.DoSavestate( file );
		RefreshMixer();
	}

	private static bool IsLengthRegister( int register )
	{
		return register is Register.NR11 or Register.NR21 or Register.NR31 or Register.NR41;
	}

	private static bool IsDacRegister( int register )
	{
		return register is Register.NR12 or Register.NR22 or Register.NR30 or Register.NR42;
	}

	private bool IsActive( int channel ) => channel switch
	{
		0 => _pulse1.IsActive,
		1 => _pulse2.IsActive,
		2 => _wave.IsActive,
		_ => _noise.IsActive
	};

	private bool IsRunDue( int cycles )
	{
		return cycles + _cyclesSinceSample >= MaxCycles || _sampleCycles >= Gb.ClockRate || _sweep.IsBusy || _wave.NeedsExactRun;
	}

	private void Process( int cycles )
	{
		bool isClocked = _gb.IsColor || !_gb.Cpu.IsStopped;
		int startDelay = isClocked ? _noise.StartDelay : 0;
		if ( startDelay != 0 && startDelay < cycles )
		{
			Process( startDelay );
			Process( cycles - startDelay );
			return;
		}

		_wave.RunLateRead( cycles );
		if ( isClocked )
			RunChannels( cycles );

		_cyclesSinceSample += cycles;
		_sampleFraction += (uint)cycles * Fraction;
		RenderIfDue();
		if ( startDelay == cycles )
			Write( Register.NR44, (byte)(_gb.Io[Register.NR44] | 0x80) );
	}

	private void RunChannels( int cycles )
	{
		_halfClock ^= cycles & 1;
		_noise.Align( cycles );
		_sweep.Run( cycles );
		_pulse1.Run( cycles );
		_pulse2.Run( cycles );
		_wave.Run( cycles );
		_noise.Run( cycles );
	}

	private bool RenderIfDue()
	{
		if ( _sampleCycles < Gb.ClockRate )
			return false;

		_sampleCycles -= Gb.ClockRate;
		(short left, short right) = _mixer.Render( this );
		_cyclesSinceSample = 0;
		_sampleFraction = _sampleFraction < GbMixer.OneSample ? 0 : _sampleFraction - GbMixer.OneSample;
		if ( SamplesWritten == SamplesPerFrame )
			return true;

		OutputBuffer[SamplesWritten * 2] = left;
		OutputBuffer[SamplesWritten * 2 + 1] = right;
		SamplesWritten++;
		return true;
	}

	private byte ReadStatus()
	{
		int status = 0x70 | (_isOn ? PowerBit : 0);
		for ( int i = 0; i < GbMixer.ChannelCount; i++ )
			if ( IsActive( i ) )
				status |= 1 << i;
		return (byte)status;
	}

	private void WritePower( byte value )
	{
		bool isOn = (value & PowerBit) != 0;
		if ( isOn && !_isOn )
			PowerOn();
		else if ( !isOn && _isOn )
			PowerOff();
		_gb.Io[Register.NR52] = value;
	}

	private void PowerOn()
	{
		int length1 = _pulse1.Length.Value;
		int length2 = _pulse2.Length.Value;
		int length3 = _wave.Length.Value;
		int length4 = _noise.Length.Value;
		Clear();
		_isOn = true;
		_halfClock = 1;
		_pulse1.PowerOn();
		_pulse2.PowerOn();
		_wave.PowerOn();
		if ( (_gb.Timer.Divider & (_gb.IsDoubleSpeed ? 0x2000 : 0x1000)) != 0 )
		{
			_skippedTick = SkippedTick.Next;
			_sequence = 1;
		}

		if ( _gb.IsColor )
			return;

		_pulse1.Length.Value = length1;
		_pulse2.Length.Value = length2;
		_wave.Length.Value = length3;
		_noise.Length.Value = length4;
	}

	private void PowerOff()
	{
		for ( int i = 0; i < GbMixer.ChannelCount; i++ )
			UpdateSample( i, 0, 0 );
		Array.Clear( _levels );
		Clear();
		_gb.Io.AsSpan( Register.NR10, Register.WaveStart - Register.NR10 ).Clear();
	}

	private void Clear()
	{
		_isOn = _hasEnvelopeTick = false;
		_halfClock = _sequence = 0;
		_skippedTick = SkippedTick.None;
		_pulse1.Clear();
		_pulse2.Clear();
		_sweep.Clear();
		_wave.Clear();
		_noise.Clear();
	}

	private void WriteChannels( int register, byte value )
	{
		switch ( register )
		{
			case Register.NR10:
				_sweep.Write( value );
				break;
			case >= Register.NR11 and <= Register.NR14:
				WritePulse( _pulse1, register - Register.NR11, value );
				break;
			case >= Register.NR21 and <= Register.NR24:
				WritePulse( _pulse2, register - Register.NR21, value );
				break;
			case >= Register.NR30 and <= Register.NR34:
				WriteWave( register, value );
				break;
			case >= Register.NR41 and <= Register.NR44:
				WriteNoise( register, value );
				break;
		}
	}

	private void WritePulse( PulseChannel pulse, int register, byte value )
	{
		switch ( register )
		{
			case 0:
				pulse.Length.Load( value );
				break;
			case 1:
				pulse.WriteEnvelope( value );
				break;
			case 2:
				pulse.WritePeriodLow( value );
				break;
			case 3:
				bool wasActive = pulse.IsActive;
				pulse.WritePeriodHigh( value );
				if ( pulse == _pulse1 && (value & 0x80) != 0 )
					_sweep.Restart( wasActive );
				if ( pulse.Length.WriteControl( value, IsLengthTickDue ) )
					pulse.Stop();
				break;
		}
	}

	private void WriteWave( int register, byte value )
	{
		switch ( register )
		{
			case Register.NR30:
				_wave.WriteDac( value );
				break;
			case Register.NR31:
				_wave.Length.Load( value );
				break;
			case Register.NR32:
				_wave.WriteVolume( value );
				break;
			case Register.NR33:
				_wave.WritePeriodLow( value );
				break;
			case Register.NR34:
				_wave.WritePeriodHigh( value );
				if ( _wave.Length.WriteControl( value, IsLengthTickDue ) )
					_wave.Stop();
				break;
		}
	}

	private void WriteNoise( int register, byte value )
	{
		switch ( register )
		{
			case Register.NR41:
				_noise.Length.Load( value );
				break;
			case Register.NR42:
				_noise.WriteEnvelope( value );
				break;
			case Register.NR43:
				_noise.WriteClock( value );
				break;
			case Register.NR44:
				_noise.WriteTrigger( value );
				if ( _noise.Length.WriteControl( value, IsLengthTickDue ) )
					_noise.Stop();
				break;
		}
	}

	private void CountDownEnvelopes()
	{
		_pulse1.Envelope.CountDown();
		_pulse2.Envelope.CountDown();
		_noise.Envelope.CountDown();
	}

	private void TickChannelEnvelopes()
	{
		_pulse1.TickEnvelope();
		_pulse2.TickEnvelope();
		_noise.TickEnvelope();
	}

	private void TickLengths()
	{
		if ( _pulse1.Length.Tick() )
			_pulse1.Stop();
		if ( _pulse2.Length.Tick() )
			_pulse2.Stop();
		if ( _wave.Length.Tick() )
			_wave.Stop();
		if ( _noise.Length.Tick() )
			_noise.Stop();
	}

	private bool HasEnabledDac()
	{
		for ( int i = 0; i < GbMixer.ChannelCount; i++ )
			if ( IsDacEnabled( i ) )
				return true;
		return false;
	}

	private void ConnectDacs()
	{
		for ( int i = 0; i < GbMixer.ChannelCount; i++ )
			if ( IsDacEnabled( i ) )
				_mixer.ConnectDac( i );
	}

	private void RefreshMixer()
	{
		for ( int i = 0; i < GbMixer.ChannelCount; i++ )
			_mixer.Update( i, _levels[i], _sampleFraction );
	}
}
