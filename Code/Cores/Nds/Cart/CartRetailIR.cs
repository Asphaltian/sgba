namespace Emulotl.Nds;

public sealed class CartRetailIR : CartRetail
{
	private byte IRCmd;
	private uint IRPos;

	public CartRetailIR( byte[] rom, uint chipid, bool badDSiDump, uint savememtype, NdsSaveData save ) : base( rom, chipid, badDSiDump, savememtype, save ) { }

	public override void Reset()
	{
		base.Reset();
		IRCmd = 0;
	}

	public override void SPISelect()
	{
		base.SPISelect();
		IRPos = 0;
	}

	public override byte SPITransmitReceive( byte val )
	{
		if ( IRPos == 0 )
		{
			IRCmd = val;
			IRPos++;
			return 0;
		}

		IRPos++;
		return IRCmd switch
		{
			0x00 => base.SPITransmitReceive( val ),
			0x08 => 0xAA,
			_ => 0,
		};
	}

	public override void DoSavestate( Savestate file )
	{
		base.DoSavestate( file );

		file.Var( ref IRCmd );
		file.Var( ref IRPos );
	}
}
