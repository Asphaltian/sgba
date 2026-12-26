namespace Emulotl.Gb;

public sealed class PlainCartridge( Gb gb, byte[] rom, CartridgeHeader header ) : Cartridge( gb, rom, header )
{
	public override void WriteRom( ushort address, byte value ) { }
}
