namespace Emulotl.Gb;

public sealed class Mmm01Cartridge( Gb gb, byte[] rom, CartridgeHeader header ) : Cartridge( gb, rom, header )
{
	private const int MenuBank = -1;
	private const int FixedMenuBank = -2;

	private int _romLow, _romMiddle, _romHigh, _romMask;
	private int _ramLow, _ramHigh, _ramMask;
	private bool _isLocked;
	private bool _isMbc1ModeFixed;
	private bool _isMbc1Mode;
	private bool _isMultiplexed;

	public override void Reset()
	{
		base.Reset();
		RomBank = MenuBank;
		FixedBank = FixedMenuBank;
		_romLow = _romMiddle = _romHigh = _romMask = _ramLow = _ramHigh = 0;
		_ramMask = 3;
		_isLocked = _isMbc1ModeFixed = _isMbc1Mode = _isMultiplexed = false;
	}

	public override void WriteRom( ushort address, byte value )
	{
		switch ( address >> 13 )
		{
			case 0:
				IsRamEnabled = IsRamKey( value );
				if ( _isLocked )
					break;
				_ramMask = value >> 4 & 3;
				_isLocked = (value & 0x40) != 0;
				break;
			case 1:
				if ( !_isLocked )
					_romMiddle = value >> 5 & 3;
				_romLow = _romLow & _romMask << 1 | value & ~(_romMask << 1) & 0x1F;
				break;
			case 2:
				WriteRamBank( value );
				break;
			default:
				WriteMode( value );
				break;
		}

		if ( _isLocked )
			Map();
	}

	public override void DoSavestate( Savestate file )
	{
		base.DoSavestate( file );
		file.Var( ref _romLow );
		file.Var( ref _romMiddle );
		file.Var( ref _romHigh );
		file.Var( ref _romMask );
		file.Var( ref _ramLow );
		file.Var( ref _ramHigh );
		file.Var( ref _ramMask );
		file.Var( ref _isLocked );
		file.Var( ref _isMbc1ModeFixed );
		file.Var( ref _isMbc1Mode );
		file.Var( ref _isMultiplexed );
	}

	private void WriteRamBank( byte value )
	{
		_ramLow = (value | ~_ramMask) & 3;
		if ( _isLocked )
			return;

		_ramHigh = value >> 2 & 3;
		_romHigh = value >> 4 & 3;
		_isMbc1ModeFixed = (value & 0x40) != 0;
	}

	private void WriteMode( byte value )
	{
		if ( !_isMbc1ModeFixed )
			_isMbc1Mode = (value & 1) != 0;
		if ( _isLocked )
			return;

		_romMask = value >> 2 & 0xF;
		_isMultiplexed = (value & 0x40) != 0;
	}

	private void Map()
	{
		int middle = _isMultiplexed ? _ramLow : _romMiddle;
		int fixedMiddle = _isMultiplexed && _isMbc1Mode ? 0 : middle;
		RomBank = _romLow | middle << 5 | _romHigh << 7;
		FixedBank = _romLow & _romMask << 1 | fixedMiddle << 5 | _romHigh << 7;
		RamBank = (_isMultiplexed ? _romMiddle : _ramLow) | _ramHigh << 2;
		if ( RomBank == FixedBank )
			RomBank++;
	}
}
