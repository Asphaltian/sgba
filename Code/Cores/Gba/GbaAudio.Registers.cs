namespace Emulotl.Gba;

public partial class GbaAudio
{
	public ushort WriteRegister( uint offset, ushort value )
	{
		if ( offset != 0x082 )
			Sample( Gba.Timing.Now );

		byte low = (byte)value;
		byte high = (byte)(value >> 8);
		switch ( offset )
		{
			case 0x060:
				WriteNR10( low );
				return (ushort)(value & 0x007F);
			case 0x062:
				WriteNR11( low );
				WriteNR12( high );
				return (ushort)(value & 0xFFC0);
			case 0x064:
				WriteNR13( low );
				WriteNR14( high );
				return (ushort)(value & 0x4000);
			case 0x068:
				WriteNR21( low );
				WriteNR22( high );
				return (ushort)(value & 0xFFC0);
			case 0x06C:
				WriteNR23( low );
				WriteNR24( high );
				return (ushort)(value & 0x4000);
			case 0x070:
				_ch3.Size = (value & 0x20) != 0;
				_ch3.Bank = (value & 0x40) != 0;
				WriteNR30( low );
				return (ushort)(value & 0x00E0);
			case 0x072:
				WriteNR31( low );
				_ch3.Volume = high >> 5;
				return (ushort)(value & 0xE000);
			case 0x074:
				WriteNR33( low );
				WriteNR34( high );
				return (ushort)(value & 0x4000);
			case 0x078:
				WriteNR41( low );
				WriteNR42( high );
				return (ushort)(value & 0xFF00);
			case 0x07C:
				WriteNR43( low );
				WriteNR44( high );
				return (ushort)(value & 0x40FF);
			case 0x080:
				WriteNR50( low );
				WriteNR51( high );
				return (ushort)(value & 0xFF77);
			case 0x082:
				WriteSoundCntHigh( value );
				return (ushort)(value & 0x770F);
			case 0x084:
				WriteSoundCntX( low );
				return ReadSoundCntX();
			case 0x088:
				value &= 0xC3FE;
				WriteSoundBias( value );
				return value;
			default:
				return value;
		}
	}

	public ushort WriteRegister8( uint offset, byte value, ushort current )
	{
		Sample( Gba.Timing.Now );

		switch ( offset )
		{
			case 0x062:
				WriteNR11( value );
				return (ushort)((current & 0xFF00) | (value & 0xC0));
			case 0x063:
				WriteNR12( value );
				return (ushort)((current & 0x00C0) | (value << 8));
			case 0x064:
				WriteNR13( value );
				return current;
			case 0x065:
				WriteNR14( value );
				return (ushort)((value & 0x40) << 8);
			case 0x068:
				WriteNR21( value );
				return (ushort)((current & 0xFF00) | (value & 0xC0));
			case 0x069:
				WriteNR22( value );
				return (ushort)((current & 0x00C0) | (value << 8));
			case 0x06C:
				WriteNR23( value );
				return current;
			case 0x06D:
				WriteNR24( value );
				return (ushort)((value & 0x40) << 8);
			case 0x072:
				WriteNR31( value );
				return current;
			case 0x073:
				_ch3.Volume = value >> 5;
				return (ushort)((value & 0xE0) << 8);
			case 0x074:
				WriteNR33( value );
				return current;
			case 0x075:
				WriteNR34( value );
				return (ushort)((value & 0x40) << 8);
			case 0x078:
				WriteNR41( value );
				return current;
			case 0x079:
				WriteNR42( value );
				return (ushort)(value << 8);
			case 0x07C:
				WriteNR43( value );
				return (ushort)((current & 0x4000) | value);
			case 0x07D:
				WriteNR44( value );
				return (ushort)((current & 0x00FF) | ((value & 0x40) << 8));
			default:
				return current;
		}
	}

	public ushort ReadSoundCntX()
	{
		int status = Enable ? 0x80 : 0;
		if ( _ch1.Playing ) status |= 1;
		if ( _ch2.Playing ) status |= 2;
		if ( _ch3.Playing ) status |= 4;
		if ( _ch4.Playing ) status |= 8;
		return (ushort)status;
	}

	public void WriteWaveRam( uint offset, uint value )
	{
		RunPsg( Gba.Timing.Now, 0x4 );
		_ch3.WaveData[WaveIndex( offset )] = value;
	}

	public uint ReadWaveRam( uint offset )
	{
		RunPsg( Gba.Timing.Now, 0x4 );
		return _ch3.WaveData[WaveIndex( offset )];
	}

	public void ClearWaveRam() => Array.Clear( _ch3.WaveData );

	private int WaveIndex( uint offset )
	{
		int bank = !Enable || !_ch3.Bank ? 4 : 0;
		return bank | (int)((offset >> 2) & 3);
	}

	private void WriteSoundCntHigh( ushort value )
	{
		_volume = value & 3;
		_volumeChA = (value & 0x0004) != 0;
		_volumeChB = (value & 0x0008) != 0;
		_chARight = (value & 0x0100) != 0;
		_chALeft = (value & 0x0200) != 0;
		_chATimer = (value & 0x0400) != 0;
		_chBRight = (value & 0x1000) != 0;
		_chBLeft = (value & 0x2000) != 0;
		_chBTimer = (value & 0x4000) != 0;

		if ( (value & 0x0800) != 0 )
			_fifoA.Write = _fifoA.Read = 0;
		if ( (value & 0x8000) != 0 )
			_fifoB.Write = _fifoB.Read = 0;
	}

	private void WriteSoundCntX( byte value )
	{
		bool wasEnabled = Enable;
		Enable = (value & 0x80) != 0;
		if ( Enable )
		{
			if ( !wasEnabled )
				_frame = 7;
			return;
		}

		DisablePsg();

		ushort[] io = Gba.Memory.Io;
		for ( uint offset = 0x060; offset < 0x082; offset += 2 )
			io[offset >> 1] = 0;

		_ch3.Size = false;
		_ch3.Bank = false;
		_ch3.Volume = 0;
		_volume = 0;
		_volumeChA = false;
		_volumeChB = false;
		io[0x082 >> 1] &= 0xFF00;
	}

	private void WriteSoundBias( ushort value )
	{
		_soundBias = value;
		int interval = 0x200 >> Resolution;
		if ( interval == _sampleInterval )
			return;

		SetSampleInterval( interval );
		_sampleIndex = (int)((Gba.Timing.Now - _lastSample) >> (9 - Resolution));
		if ( _sampleIndex >= MaxSamples )
			_sampleIndex = 0;
	}
}
