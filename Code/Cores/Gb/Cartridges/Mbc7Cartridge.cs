namespace Emulotl.Gb;

public sealed class Mbc7Cartridge( Gb gb, byte[] rom, CartridgeHeader header ) : Cartridge( gb, rom, header )
{
	private const byte RamKey = 0x0A;
	private const byte SecondRamKey = 0x40;
	private const byte EraseLatch = 0x55;
	private const byte TakeLatch = 0xAA;
	private const int ErasedTilt = 0x8000;
	private const int CenteredTilt = 0x81D0;
	private const int TiltShift = 21;

	private readonly Mbc7Eeprom _eeprom = new();
	private MotionState _motion;
	private bool _isSecondRamEnabled;
	private ushort _tiltX;
	private ushort _tiltY;

	private bool IsMapped( ushort address ) => IsRamEnabled && _isSecondRamEnabled && address < 0xB000;

	public override void Reset()
	{
		base.Reset();
		_isSecondRamEnabled = false;
		_tiltX = _tiltY = ErasedTilt;
		_eeprom.Reset();
	}

	public override void SetMotion( MotionState motion ) => _motion = motion;

	public override void WriteRom( ushort address, byte value )
	{
		switch ( address >> 13 )
		{
			case 0:
				IsRamEnabled = value == RamKey;
				break;
			case 1:
				RomBank = value;
				break;
			case 2:
				_isSecondRamEnabled = value == SecondRamKey;
				break;
		}
	}

	public override byte ReadRam( ushort address )
	{
		if ( !IsMapped( address ) )
			return 0xFF;

		return (address >> 4 & 0xF) switch
		{
			2 => (byte)_tiltX,
			3 => (byte)(_tiltX >> 8),
			4 => (byte)_tiltY,
			5 => (byte)(_tiltY >> 8),
			6 => 0,
			8 => _eeprom.Read(),
			_ => 0xFF
		};
	}

	public override void WriteRam( ushort address, byte value )
	{
		if ( !IsMapped( address ) )
			return;

		switch ( address >> 4 & 0xF )
		{
			case 0 when value == EraseLatch:
				_tiltX = _tiltY = ErasedTilt;
				break;
			case 1 when value == TakeLatch:
				_tiltX = (ushort)(CenteredTilt + (-_motion.TiltX >> TiltShift));
				_tiltY = (ushort)(CenteredTilt + (-_motion.TiltY >> TiltShift));
				break;
			case 8:
				if ( _eeprom.Write( Ram, value ) )
					MarkDirty();
				break;
		}
	}

	public override void DoSavestate( Savestate file )
	{
		base.DoSavestate( file );
		file.Var( ref _isSecondRamEnabled );
		file.Var( ref _tiltX );
		file.Var( ref _tiltY );
		_eeprom.DoSavestate( file );
	}
}
