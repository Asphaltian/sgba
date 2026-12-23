namespace Emulotl.Nds;

public sealed class CartRetailBT : CartRetail
{
	public CartRetailBT( byte[] rom, uint chipid, uint savememtype, NdsSaveData save ) : base( rom, chipid, false, savememtype, save ) { }

	public override byte SPITransmitReceive( byte val ) => 0;
}
