namespace Emulotl.Gb;

public sealed class Mbc2Cartridge( Gb gb, byte[] rom, CartridgeHeader header ) : Cartridge( gb, rom, header )
{
	public override void WriteRom( ushort address, byte value )
	{
		if ( address >= 0x4000 )
			return;

		if ( (address & 0x100) == 0 )
			IsRamEnabled = IsRamKey( value );
		else
			RomBank = Math.Max( value & 0xF, 1 );
	}

	public override byte ReadRam( ushort address ) => IsRamEnabled ? (byte)(ReadRamBank( address, 0 ) | 0xF0) : base.ReadRam( address );
}
