using System.IO;

namespace Emulotl.Gba;

public partial class GbaAudio
{
	private static readonly ushort[] SerializedRegisters =
	[
		0x060, 0x062, 0x064, 0x068, 0x06C, 0x070, 0x072, 0x074, 0x078, 0x07C, 0x080, 0x082, 0x084
	];

	public void Serialize( BinaryWriter w )
	{
		w.Write( Enable );
		w.Write( _soundBias );
		foreach ( ushort offset in SerializedRegisters )
			w.Write( Gba.Memory.Io[offset >> 1] );
		foreach ( uint word in _ch3.WaveData )
			w.Write( word );

		w.Write( _sampleEvent.When );
		w.Write( _frameEvent.When );
		w.Write( _frame );
		w.Write( _lastSample );

		w.Write( _volumeRight );
		w.Write( _volumeLeft );
		WriteOutput( w, _outputRight );
		WriteOutput( w, _outputLeft );
		w.Write( _volume );
		w.Write( _volumeChA );
		w.Write( _volumeChB );
		w.Write( _chARight );
		w.Write( _chALeft );
		w.Write( _chATimer );
		w.Write( _chBRight );
		w.Write( _chBLeft );
		w.Write( _chBTimer );

		WriteFifo( w, _fifoA );
		WriteFifo( w, _fifoB );

		WriteSquare( w, ref _ch1 );
		w.Write( _sweep.Shift );
		w.Write( _sweep.Direction );
		w.Write( _sweep.Time );
		w.Write( _sweep.Step );
		w.Write( _sweep.Enable );
		w.Write( _sweep.Occurred );
		w.Write( _sweep.RealFrequency );
		WriteSquare( w, ref _ch2 );

		w.Write( _ch3.Playing );
		w.Write( _ch3.Enable );
		w.Write( _ch3.Size );
		w.Write( _ch3.Bank );
		w.Write( _ch3.Volume );
		w.Write( _ch3.Rate );
		w.Write( _ch3.Length );
		w.Write( _ch3.Stop );
		w.Write( 0 );
		w.Write( _ch3.Sample );
		w.Write( _ch3.NextUpdate );

		w.Write( _ch4.Playing );
		w.Write( _ch4.Ratio );
		w.Write( _ch4.Frequency );
		w.Write( _ch4.Power );
		w.Write( _ch4.Length );
		w.Write( _ch4.Stop );
		w.Write( _ch4.Lfsr );
		w.Write( _ch4.Sample );
		w.Write( _ch4.LastEvent );
		WriteEnvelope( w, ref _ch4.Envelope );
	}

	public void Deserialize( BinaryReader r )
	{
		Enable = r.ReadBoolean();
		_soundBias = r.ReadUInt16();
		Gba.Memory.Io[0x088 >> 1] = _soundBias;
		SetSampleInterval( 0x200 >> Resolution );
		foreach ( ushort _ in SerializedRegisters )
			r.ReadUInt16();
		for ( int i = 0; i < _ch3.WaveData.Length; i++ )
			_ch3.WaveData[i] = r.ReadUInt32();

		long sampleWhen = r.ReadInt64();
		long frameWhen = r.ReadInt64();
		Gba.Timing.Schedule( _sampleEvent, sampleWhen );
		Gba.Timing.Schedule( _frameEvent, frameWhen );
		_frame = r.ReadInt32();
		r.ReadInt64();
		_lastSample = sampleWhen - CyclesPerSampleEvent;
		_sampleIndex = 0;

		_volumeRight = r.ReadInt32();
		_volumeLeft = r.ReadInt32();
		_outputRight = ReadOutput( r );
		_outputLeft = ReadOutput( r );
		_volume = r.ReadInt32();
		_volumeChA = r.ReadBoolean();
		_volumeChB = r.ReadBoolean();
		_chARight = r.ReadBoolean();
		_chALeft = r.ReadBoolean();
		_chATimer = r.ReadBoolean();
		_chBRight = r.ReadBoolean();
		_chBLeft = r.ReadBoolean();
		_chBTimer = r.ReadBoolean();

		ReadFifo( r, _fifoA );
		ReadFifo( r, _fifoB );

		ReadSquare( r, ref _ch1 );
		_sweep.Shift = r.ReadInt32();
		_sweep.Direction = r.ReadBoolean();
		_sweep.Time = r.ReadInt32();
		_sweep.Step = r.ReadInt32();
		_sweep.Enable = r.ReadBoolean();
		_sweep.Occurred = r.ReadBoolean();
		_sweep.RealFrequency = r.ReadInt32();
		ReadSquare( r, ref _ch2 );

		_ch3.Playing = r.ReadBoolean();
		_ch3.Enable = r.ReadBoolean();
		_ch3.Size = r.ReadBoolean();
		_ch3.Bank = r.ReadBoolean();
		_ch3.Volume = r.ReadInt32();
		_ch3.Rate = r.ReadInt32();
		_ch3.Length = r.ReadInt32();
		_ch3.Stop = r.ReadBoolean();
		_ch3.Rotate( r.ReadInt32() );
		_ch3.Sample = r.ReadInt32();
		_ch3.NextUpdate = r.ReadInt64();

		_ch4.Playing = r.ReadBoolean();
		_ch4.Ratio = r.ReadInt32();
		_ch4.Frequency = r.ReadInt32();
		_ch4.Power = r.ReadBoolean();
		_ch4.Length = r.ReadInt32();
		_ch4.Stop = r.ReadBoolean();
		_ch4.Lfsr = r.ReadUInt32();
		_ch4.Sample = r.ReadInt32();
		_ch4.LastEvent = r.ReadInt64();
		ReadEnvelope( r, ref _ch4.Envelope );

		Array.Clear( _currentSamples );
		_resampler.Clear();
		SamplesWritten = 0;
	}

	public void SerializeSamples( BinaryWriter w )
	{
		w.Write( _lastSample );
		w.Write( _sampleIndex );
		for ( int i = 0; i < MaxSamples; i++ )
		{
			w.Write( _fifoA.Samples[i] );
			w.Write( _fifoB.Samples[i] );
			w.Write( _currentSamples[i * 2] );
			w.Write( _currentSamples[i * 2 + 1] );
		}
		w.Write( _fifoA.DmaSource );
		w.Write( _fifoB.DmaSource );
	}

	public void DeserializeSamples( BinaryReader r )
	{
		_lastSample = r.ReadInt64();
		_sampleIndex = r.ReadInt32();
		for ( int i = 0; i < MaxSamples; i++ )
		{
			_fifoA.Samples[i] = r.ReadSByte();
			_fifoB.Samples[i] = r.ReadSByte();
			_currentSamples[i * 2] = r.ReadInt16();
			_currentSamples[i * 2 + 1] = r.ReadInt16();
		}
		_fifoA.DmaSource = r.ReadInt32();
		_fifoB.DmaSource = r.ReadInt32();
	}

	private static void WriteOutput( BinaryWriter w, int output )
	{
		for ( int i = 0; i < 4; i++ )
			w.Write( (output & (1 << i)) != 0 );
	}

	private static int ReadOutput( BinaryReader r )
	{
		int output = 0;
		for ( int i = 0; i < 4; i++ )
		{
			if ( r.ReadBoolean() )
				output |= 1 << i;
		}
		return output;
	}

	private static void WriteFifo( BinaryWriter w, Fifo fifo )
	{
		foreach ( uint word in fifo.Buffer )
			w.Write( word );
		w.Write( fifo.Write );
		w.Write( fifo.Read );
		w.Write( fifo.InternalSample );
		w.Write( fifo.InternalRemaining );
		w.Write( fifo.Samples[MaxSamples - 1] );
	}

	private static void ReadFifo( BinaryReader r, Fifo fifo )
	{
		for ( int i = 0; i < FifoSize; i++ )
			fifo.Buffer[i] = r.ReadUInt32();
		fifo.Write = r.ReadInt32();
		fifo.Read = r.ReadInt32();
		fifo.InternalSample = r.ReadUInt32();
		fifo.InternalRemaining = r.ReadInt32();
		Array.Fill( fifo.Samples, r.ReadSByte() );
	}

	private static void WriteSquare( BinaryWriter w, ref SquareChannel channel )
	{
		w.Write( channel.Playing );
		w.Write( channel.Frequency );
		w.Write( channel.Length );
		w.Write( channel.Stop );
		w.Write( channel.Index );
		w.Write( channel.Duty );
		w.Write( channel.Sample );
		w.Write( channel.LastUpdate );
		WriteEnvelope( w, ref channel.Envelope );
	}

	private static void ReadSquare( BinaryReader r, ref SquareChannel channel )
	{
		channel.Playing = r.ReadBoolean();
		channel.Frequency = r.ReadInt32();
		channel.Length = r.ReadInt32();
		channel.Stop = r.ReadBoolean();
		channel.Index = r.ReadInt32();
		channel.Duty = r.ReadInt32();
		channel.Sample = r.ReadInt32();
		channel.LastUpdate = r.ReadInt64();
		ReadEnvelope( r, ref channel.Envelope );
	}

	private static void WriteEnvelope( BinaryWriter w, ref Envelope envelope )
	{
		w.Write( envelope.Volume );
		w.Write( envelope.StepTime );
		w.Write( envelope.Direction );
		w.Write( envelope.InitialVolume );
		w.Write( envelope.Dead );
		w.Write( envelope.NextStep );
	}

	private static void ReadEnvelope( BinaryReader r, ref Envelope envelope )
	{
		envelope.Volume = r.ReadInt32();
		envelope.StepTime = r.ReadInt32();
		envelope.Direction = r.ReadBoolean();
		envelope.InitialVolume = r.ReadInt32();
		envelope.Dead = r.ReadInt32();
		envelope.NextStep = r.ReadInt32();
	}
}
