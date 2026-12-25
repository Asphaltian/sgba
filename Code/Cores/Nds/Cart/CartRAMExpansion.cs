namespace Emulotl.Nds;

public sealed class CartRAMExpansion : GBACartCommon
{
	private readonly byte[] RAM = new byte[0x800000];
	private ushort RAMEnable;

	public override uint Type => 0x201;

	public override void Reset()
	{
		Array.Fill( RAM, (byte)0xFF );
		RAMEnable = 1;
	}

	public override void DoSavestate( Savestate file )
	{
		file.VarArray( RAM );
		file.Var( ref RAMEnable );
	}

	public override ushort ROMRead( uint addr )
	{
		addr &= 0x01FFFFFF;

		if ( addr >= 0x01000000 )
			return addr < 0x01800000 && RAMEnable != 0 ? NDS.Read16( RAM, addr & 0x7FFFFF ) : (ushort)0xFFFF;

		return addr switch
		{
			0xB2 => 0x0000,
			0xB4 => 0x2400,
			0xB6 => 0x2424,
			0xBE => 0x7FFF,
			0x1FFFE => 0x7FFF,
			0x240000 => RAMEnable,
			0x240002 => 0x0000,
			_ => 0xFFFF,
		};
	}

	public override void ROMWrite( uint addr, ushort val )
	{
		addr &= 0x01FFFFFF;

		if ( addr == 0x240000 )
			RAMEnable = (ushort)(val & 0x0001);
		else if ( addr is >= 0x01000000 and < 0x01800000 && RAMEnable != 0 )
			NDS.Write16( RAM, addr & 0x7FFFFF, val );
	}
}
