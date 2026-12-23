namespace Emulotl.Gba;

public partial class GbaAudio
{
	private const int TimingFactor = 4;

	private struct Envelope
	{
		public int StepTime;
		public bool Direction;
		public int InitialVolume;
		public int Volume;
		public int Dead;
		public int NextStep;
	}

	private struct SquareChannel
	{
		public bool Playing;
		public Envelope Envelope;
		public int Duty;
		public int Index;
		public int Sample;
		public int Frequency;
		public int Length;
		public bool Stop;
		public long LastUpdate;
	}

	private struct Sweep
	{
		public int Shift;
		public bool Direction;
		public int Time;
		public int Step;
		public bool Enable;
		public bool Occurred;
		public int RealFrequency;
	}

	private sealed class WaveChannel
	{
		public readonly uint[] WaveData = new uint[8];
		public bool Playing;
		public bool Enable;
		public bool Size;
		public bool Bank;
		public int Volume;
		public int Rate;
		public int Length;
		public bool Stop;
		public int Sample;
		public long NextUpdate;

		public void Reset()
		{
			Array.Clear( WaveData );
			Playing = Enable = Size = Bank = Stop = false;
			Volume = Rate = Length = Sample = 0;
			NextUpdate = 0;
		}

		public int Rotate( int steps )
		{
			int start = Size || Bank ? 7 : 3;
			int end = !Size && Bank ? 4 : 0;
			int sample = Sample;
			for ( int step = 0; step < steps; step++ )
			{
				uint carry = WaveData[end] & 0x000000F0;
				for ( int i = start; i >= end; i-- )
				{
					uint word = WaveData[i];
					WaveData[i] = ((word & 0x0F0F0F0F) << 4) | ((word & 0xF0F0F000) >> 12) | (carry << 20);
					carry = word & 0x000000F0;
				}
				sample = (int)(carry >> 4);
			}
			return sample;
		}
	}

	private struct NoiseChannel
	{
		public bool Playing;
		public Envelope Envelope;
		public int Ratio;
		public int Frequency;
		public bool Power;
		public int Length;
		public bool Stop;
		public uint Lfsr;
		public int Sample;
		public long LastEvent;

		public readonly int Cycles => ((Ratio != 0 ? 2 * Ratio : 1) << Frequency) * 8 * TimingFactor;
	}

	private SquareChannel _ch1;
	private Sweep _sweep;
	private SquareChannel _ch2;
	private readonly WaveChannel _ch3 = new();
	private NoiseChannel _ch4;
	private int _frame;

	private int _volumeRight;
	private int _volumeLeft;
	private int _outputRight;
	private int _outputLeft;

	private static ReadOnlySpan<byte> SquareDuty =>
	[
		0, 0, 0, 0, 0, 0, 0, 1,
		1, 0, 0, 0, 0, 0, 0, 1,
		1, 0, 0, 0, 0, 1, 1, 1,
		0, 1, 1, 1, 1, 1, 1, 0,
	];

	private static ReadOnlySpan<byte> NoiseMask =>
	[
		0x3F, 0x3E, 0x3C, 0x3D, 0x39, 0x38, 0x3A, 0x3B,
		0x33, 0x32, 0x30, 0x31, 0x35, 0x34, 0x36, 0x37,
		0x27, 0x26, 0x24, 0x25, 0x21, 0x20, 0x22, 0x23,
		0x2B, 0x2A, 0x28, 0x29, 0x2D, 0x2C, 0x2E, 0x2F,
		0x0F, 0x0E, 0x0C, 0x0D, 0x09, 0x08, 0x0A, 0x0B,
		0x03, 0x02, 0x00, 0x01, 0x05, 0x04, 0x06, 0x07,
		0x17, 0x16, 0x14, 0x15, 0x11, 0x10, 0x12, 0x13,
		0x1B, 0x1A, 0x18, 0x19, 0x1D, 0x1C, 0x1E, 0x1F,
	];

	private void ResetPsg()
	{
		_ch1 = default;
		_ch1.Envelope.Dead = 2;
		_sweep = default;
		_sweep.Time = 8;
		_ch2 = default;
		_ch2.Envelope.Dead = 2;
		_ch3.Reset();
		_ch4 = default;
		_ch4.Envelope.Dead = 2;
		_frame = 0;
		_volumeRight = _volumeLeft = 0;
		_outputRight = _outputLeft = 0;
	}

	private void RunPsg( long timestamp, int channels )
	{
		if ( !Enable )
			return;

		if ( (channels & 0x1) != 0 )
			RunSquare( ref _ch1, timestamp, channels == 0x1 );
		if ( (channels & 0x2) != 0 )
			RunSquare( ref _ch2, timestamp, channels == 0x2 );
		if ( (channels & 0x4) != 0 && _ch3.Playing )
			RunWave( timestamp );
		if ( (channels & 0x8) != 0 && _ch4.Playing )
			RunNoise( timestamp );
	}

	private static void RunSquare( ref SquareChannel channel, long timestamp, bool force )
	{
		long diff = timestamp - channel.LastUpdate;
		if ( !force && diff <= 0x40000000 && (!channel.Playing || channel.Envelope.Dead == 2) )
			return;

		int period = 4 * (2048 - channel.Frequency) * TimingFactor;
		if ( diff < period )
			return;

		long steps = diff / period;
		channel.Index = (int)((channel.Index + steps) & 7);
		channel.LastUpdate += steps * period;
		UpdateSquareSample( ref channel );
	}

	private void RunWave( long timestamp )
	{
		int cycles = 2 * (2048 - _ch3.Rate) * TimingFactor;
		long diff = timestamp - _ch3.NextUpdate;
		if ( diff < 0 )
			return;

		long steps = diff / cycles + 1;
		int sample = _ch3.Rotate( (int)(steps & (_ch3.Size ? 0x3F : 0x1F)) );
		int shift = _ch3.Volume switch
		{
			0 => 4,
			1 => 0,
			2 => 1,
			_ => 2
		};
		if ( _ch3.Volume > 3 )
			sample += sample << 1;

		_ch3.Sample = sample >> shift;
		_ch3.NextUpdate += steps * cycles;
	}

	private void RunNoise( long timestamp )
	{
		int cycles = _ch4.Cycles;
		long diff = timestamp - _ch4.LastEvent;
		if ( diff < cycles )
			return;

		uint coefficient = _ch4.Power ? 0x4040u : 0x4000u;
		uint bit = 0;
		long last = 0;
		if ( !_ch4.Power )
		{
			uint mask = NoiseMask[0];
			for ( ; last + cycles * 5L <= diff; last += cycles * 5L )
			{
				mask = NoiseMask[(int)(_ch4.Lfsr & 0x3F)];
				_ch4.Lfsr = ((_ch4.Lfsr >> 5) | (mask << 10)) & 0x7FFF;
			}
			bit = mask & 1;
		}

		for ( ; last + cycles <= diff; last += cycles )
		{
			bit = (_ch4.Lfsr ^ (_ch4.Lfsr >> 1) ^ 1) & 1;
			_ch4.Lfsr >>= 1;
			if ( bit != 0 )
				_ch4.Lfsr |= coefficient;
			else
				_ch4.Lfsr &= ~coefficient;
		}

		_ch4.Sample = (int)bit * _ch4.Envelope.Volume;
		_ch4.LastEvent += last;
	}

	private void UpdateFrame()
	{
		if ( !Enable )
			return;

		RunPsg( Gba.Timing.Now, 0x7 );
		_frame = (_frame + 1) & 7;

		switch ( _frame )
		{
			case 2:
			case 6:
				if ( _sweep.Enable && --_sweep.Step == 0 && !UpdateSweep( false ) )
					_ch1.Playing = false;
				ClockLengths();
				break;
			case 0:
			case 4:
				ClockLengths();
				break;
			case 7:
				ClockSquareEnvelope( ref _ch1 );
				ClockSquareEnvelope( ref _ch2 );
				if ( _ch4.Playing && ClockEnvelope( ref _ch4.Envelope ) )
					_ch4.Sample = _ch4.Sample > 0 ? _ch4.Envelope.Volume : 0;
				break;
		}
	}

	private void ClockLengths()
	{
		ClockLength( ref _ch1.Length, _ch1.Stop, ref _ch1.Playing );
		ClockLength( ref _ch2.Length, _ch2.Stop, ref _ch2.Playing );
		ClockLength( ref _ch3.Length, _ch3.Stop, ref _ch3.Playing );
		ClockLength( ref _ch4.Length, _ch4.Stop, ref _ch4.Playing );
	}

	private static void ClockLength( ref int length, bool stop, ref bool playing )
	{
		if ( length != 0 && stop && --length == 0 )
			playing = false;
	}

	private static void ClockSquareEnvelope( ref SquareChannel channel )
	{
		if ( channel.Playing && ClockEnvelope( ref channel.Envelope ) )
			UpdateSquareSample( ref channel );
	}

	private static bool ClockEnvelope( ref Envelope envelope )
	{
		if ( envelope.Dead != 0 || --envelope.NextStep != 0 )
			return false;

		envelope.Volume += envelope.Direction ? 1 : -1;
		if ( envelope.Volume >= 15 )
		{
			envelope.Volume = 15;
			envelope.Dead = 1;
		}
		else if ( envelope.Volume <= 0 )
		{
			envelope.Volume = 0;
			envelope.Dead = 2;
		}
		else
		{
			envelope.NextStep = envelope.StepTime;
		}
		return true;
	}

	private void SamplePsg( out short left, out short right )
	{
		int noise = _ch4.Sample;
		left = (short)(((MixPsg( _outputLeft ) + ((_outputLeft & 8) != 0 ? noise : 0)) << 3) * (1 + _volumeLeft));
		right = (short)(((MixPsg( _outputRight ) + ((_outputRight & 8) != 0 ? noise : 0)) << 3) * (1 + _volumeRight));
	}

	private int MixPsg( int output )
	{
		int sample = 0;
		if ( (output & 1) != 0 ) sample += _ch1.Sample;
		if ( (output & 2) != 0 ) sample += _ch2.Sample;
		if ( (output & 4) != 0 ) sample += _ch3.Sample;
		return sample;
	}

	private void DisablePsg()
	{
		_ch1.Playing = _ch2.Playing = _ch3.Playing = _ch4.Playing = false;

		WriteNR10( 0 );
		WriteNR12( 0 );
		WriteNR13( 0 );
		WriteNR14( 0 );
		WriteNR22( 0 );
		WriteNR23( 0 );
		WriteNR24( 0 );
		WriteNR30( 0 );
		_ch3.Volume = 0;
		_ch3.Sample = 0;
		WriteNR33( 0 );
		WriteNR34( 0 );
		WriteNR42( 0 );
		WriteNR43( 0 );
		WriteNR44( 0 );
		WriteNR50( 0 );
		WriteNR51( 0 );
		WriteNR11( 0 );
		WriteNR21( 0 );
		WriteNR31( 0 );
		WriteNR41( 0 );
	}

	private void WriteNR10( byte value )
	{
		RunPsg( Gba.Timing.Now, 0x1 );
		_sweep.Shift = value & 7;
		bool oldDirection = _sweep.Direction;
		_sweep.Direction = (value & 8) != 0;
		if ( _sweep.Occurred && oldDirection && !_sweep.Direction )
			_ch1.Playing = false;
		_sweep.Occurred = false;
		_sweep.Time = (value >> 4) & 7;
		if ( _sweep.Time == 0 )
			_sweep.Time = 8;
	}

	private void WriteNR11( byte value )
	{
		RunPsg( Gba.Timing.Now, 0x1 );
		WriteDuty( ref _ch1, value );
	}

	private void WriteNR12( byte value )
	{
		RunPsg( Gba.Timing.Now, 0x1 );
		if ( !WriteEnvelope( ref _ch1.Envelope, value ) )
			_ch1.Playing = false;
	}

	private void WriteNR13( byte value )
	{
		RunPsg( Gba.Timing.Now, 0x1 );
		_ch1.Frequency = (_ch1.Frequency & 0x700) | value;
	}

	private void WriteNR14( byte value )
	{
		RunPsg( Gba.Timing.Now, 0x1 );
		_ch1.Frequency = (_ch1.Frequency & 0xFF) | ((value & 7) << 8);
		WriteStop( ref _ch1.Stop, ref _ch1.Length, ref _ch1.Playing, value );
		if ( (value & 0x80) == 0 )
			return;

		_ch1.Playing = ResetEnvelope( ref _ch1.Envelope );
		_sweep.RealFrequency = _ch1.Frequency;
		_sweep.Step = _sweep.Time;
		_sweep.Enable = _sweep.Step != 8 || _sweep.Shift != 0;
		_sweep.Occurred = false;
		if ( _ch1.Playing && _sweep.Shift != 0 )
			_ch1.Playing = UpdateSweep( true );
		ReloadLength( ref _ch1.Length, _ch1.Stop, 64 );
		UpdateSquareSample( ref _ch1 );
	}

	private void WriteNR21( byte value )
	{
		RunPsg( Gba.Timing.Now, 0x2 );
		WriteDuty( ref _ch2, value );
	}

	private void WriteNR22( byte value )
	{
		RunPsg( Gba.Timing.Now, 0x2 );
		if ( !WriteEnvelope( ref _ch2.Envelope, value ) )
			_ch2.Playing = false;
	}

	private void WriteNR23( byte value )
	{
		RunPsg( Gba.Timing.Now, 0x2 );
		_ch2.Frequency = (_ch2.Frequency & 0x700) | value;
	}

	private void WriteNR24( byte value )
	{
		RunPsg( Gba.Timing.Now, 0x2 );
		_ch2.Frequency = (_ch2.Frequency & 0xFF) | ((value & 7) << 8);
		WriteStop( ref _ch2.Stop, ref _ch2.Length, ref _ch2.Playing, value );
		if ( (value & 0x80) == 0 )
			return;

		_ch2.Playing = ResetEnvelope( ref _ch2.Envelope );
		ReloadLength( ref _ch2.Length, _ch2.Stop, 64 );
		UpdateSquareSample( ref _ch2 );
	}

	private void WriteNR30( byte value )
	{
		RunPsg( Gba.Timing.Now, 0x4 );
		_ch3.Enable = (value & 0x80) != 0;
		if ( !_ch3.Enable )
			_ch3.Playing = false;
	}

	private void WriteNR31( byte value )
	{
		RunPsg( Gba.Timing.Now, 0x4 );
		_ch3.Length = 256 - value;
	}

	private void WriteNR33( byte value )
	{
		RunPsg( Gba.Timing.Now, 0x4 );
		_ch3.Rate = (_ch3.Rate & 0x700) | value;
	}

	private void WriteNR34( byte value )
	{
		RunPsg( Gba.Timing.Now, 0x4 );
		_ch3.Rate = (_ch3.Rate & 0xFF) | ((value & 7) << 8);
		WriteStop( ref _ch3.Stop, ref _ch3.Length, ref _ch3.Playing, value );
		if ( (value & 0x80) != 0 )
		{
			_ch3.Playing = _ch3.Enable;
			ReloadLength( ref _ch3.Length, _ch3.Stop, 256 );
		}

		if ( _ch3.Playing )
			_ch3.NextUpdate = Gba.Timing.Now + (6 + 2 * (2048 - _ch3.Rate)) * TimingFactor;
	}

	private void WriteNR41( byte value )
	{
		RunPsg( Gba.Timing.Now, 0x8 );
		_ch4.Length = 64 - (value & 0x3F);
	}

	private void WriteNR42( byte value )
	{
		RunPsg( Gba.Timing.Now, 0x8 );
		if ( !WriteEnvelope( ref _ch4.Envelope, value ) )
			_ch4.Playing = false;
	}

	private void WriteNR43( byte value )
	{
		RunPsg( Gba.Timing.Now, 0x8 );
		_ch4.Ratio = value & 7;
		_ch4.Power = (value & 8) != 0;
		_ch4.Frequency = value >> 4;
	}

	private void WriteNR44( byte value )
	{
		RunPsg( Gba.Timing.Now, 0x8 );
		WriteStop( ref _ch4.Stop, ref _ch4.Length, ref _ch4.Playing, value );
		if ( (value & 0x80) == 0 )
			return;

		_ch4.Playing = ResetEnvelope( ref _ch4.Envelope );
		_ch4.Lfsr = 0;
		ReloadLength( ref _ch4.Length, _ch4.Stop, 64 );
		if ( _ch4.Playing )
			_ch4.LastEvent = Gba.Timing.Now;
	}

	private void WriteNR50( byte value )
	{
		RunPsg( Gba.Timing.Now, 0xF );
		_volumeRight = value & 7;
		_volumeLeft = (value >> 4) & 7;
	}

	private void WriteNR51( byte value )
	{
		RunPsg( Gba.Timing.Now, 0xF );
		_outputRight = value & 0xF;
		_outputLeft = value >> 4;
	}

	private void WriteStop( ref bool stop, ref int length, ref bool playing, byte value )
	{
		bool wasStop = stop;
		stop = (value & 0x40) != 0;
		if ( !wasStop && stop && length != 0 && (_frame & 1) == 0 && --length == 0 )
			playing = false;
	}

	private void ReloadLength( ref int length, bool stop, int reload )
	{
		if ( length != 0 )
			return;

		length = reload;
		if ( stop && (_frame & 1) == 0 )
			length--;
	}

	private static void WriteDuty( ref SquareChannel channel, byte value )
	{
		channel.Duty = value >> 6;
		channel.Length = 64 - (value & 0x3F);
	}

	private static void UpdateSquareSample( ref SquareChannel channel )
	{
		channel.Sample = SquareDuty[channel.Duty * 8 + channel.Index] * channel.Envelope.Volume;
	}

	private static bool WriteEnvelope( ref Envelope envelope, byte value )
	{
		envelope.StepTime = value & 7;
		envelope.Direction = (value & 8) != 0;
		envelope.InitialVolume = value >> 4;
		UpdateEnvelopeDead( ref envelope );
		return envelope.InitialVolume != 0 || envelope.Direction;
	}

	private static bool ResetEnvelope( ref Envelope envelope )
	{
		envelope.Volume = envelope.InitialVolume;
		envelope.NextStep = envelope.StepTime;
		UpdateEnvelopeDead( ref envelope );
		return envelope.InitialVolume != 0 || envelope.Direction;
	}

	private static void UpdateEnvelopeDead( ref Envelope envelope )
	{
		if ( envelope.StepTime == 0 )
		{
			envelope.Dead = envelope.Volume != 0 ? 1 : 2;
		}
		else if ( !envelope.Direction && envelope.Volume == 0 )
		{
			envelope.Dead = 2;
		}
		else if ( envelope.Direction && envelope.Volume == 0xF )
		{
			envelope.Dead = 1;
		}
		else if ( envelope.Dead != 0 )
		{
			envelope.NextStep = envelope.StepTime;
			envelope.Dead = 0;
		}
	}

	private bool UpdateSweep( bool initial )
	{
		if ( initial || _sweep.Time != 8 )
		{
			int frequency = _sweep.RealFrequency;
			if ( _sweep.Direction )
			{
				frequency -= frequency >> _sweep.Shift;
				if ( !initial && frequency >= 0 )
				{
					_ch1.Frequency = frequency;
					_sweep.RealFrequency = frequency;
				}
			}
			else
			{
				frequency += frequency >> _sweep.Shift;
				if ( frequency >= 2048 )
					return false;

				if ( !initial && _sweep.Shift != 0 )
				{
					_ch1.Frequency = frequency;
					_sweep.RealFrequency = frequency;
					if ( !UpdateSweep( true ) )
						return false;
				}
			}
			_sweep.Occurred = true;
		}
		_sweep.Step = _sweep.Time;
		return true;
	}
}
