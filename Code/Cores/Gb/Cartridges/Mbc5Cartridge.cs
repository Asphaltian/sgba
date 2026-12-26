namespace Emulotl.Gb;

public sealed class Mbc5Cartridge( Gb gb, byte[] rom, CartridgeHeader header ) : Cartridge( gb, rom, header )
{
	private const byte RamKey = 0x0A;
	private const int FullRumble = 3;

	public override void WriteRom( ushort address, byte value )
	{
		switch ( address >> 12 )
		{
			case 0 or 1:
				IsRamEnabled = value == RamKey;
				break;
			case 2:
				RomBank = RomBank & 0x100 | value;
				break;
			case 3:
				RomBank = RomBank & 0xFF | (value & 1) << 8;
				break;
			case 4 or 5:
				SelectRamBank( value );
				break;
		}
	}

	private void SelectRamBank( byte value )
	{
		RamBank = value & (HasRumble ? 7 : 0xF);
		if ( HasRumble )
			RumbleStrength = (value & 8) != 0 ? FullRumble : 0;
	}
}
