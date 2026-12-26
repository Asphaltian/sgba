namespace Emulotl.Gb;

public sealed class Mbc1Cartridge( Gb gb, byte[] rom, CartridgeHeader header ) : Cartridge( gb, rom, header )
{
	private readonly int _highShift = CartridgeHeader.IsMulticart( rom ) ? 4 : 5;
	private int _low;
	private int _high;
	private bool _banksEverything;

	public override void Reset()
	{
		base.Reset();
		_low = _high = 0;
		_banksEverything = false;
	}

	public override void WriteRom( ushort address, byte value )
	{
		switch ( address >> 13 )
		{
			case 0:
				IsRamEnabled = IsRamKey( value );
				break;
			case 1:
				_low = value & 0x1F;
				break;
			case 2:
				_high = value & 3;
				break;
			default:
				_banksEverything = (value & 1) != 0;
				break;
		}

		RomBank = _low & (1 << _highShift) - 1 | _high << _highShift;
		if ( _low == 0 )
			RomBank++;
		FixedBank = _banksEverything ? _high << _highShift : 0;
		RamBank = _banksEverything && _highShift == 5 ? _high : 0;
	}

	public override void DoSavestate( Savestate file )
	{
		base.DoSavestate( file );
		file.Var( ref _low );
		file.Var( ref _high );
		file.Var( ref _banksEverything );
	}
}
