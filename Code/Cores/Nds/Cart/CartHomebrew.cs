namespace Emulotl.Nds;

public sealed class CartHomebrew : CartCommon
{
	private readonly byte[] SectorBuffer = new byte[512];
	private uint SectorPos;

	public CartHomebrew( byte[] rom, uint chipid ) : base( rom, chipid, false )
	{
		LenientAddressing = true;
	}

	public override void ROMCommandStart( NDSCartSlot slot, byte[] cmd )
	{
		if ( ResetState ) return;

		if ( CmdEncMode != 2 )
		{
			base.ROMCommandStart( slot, cmd );
			return;
		}

		Array.Copy( cmd, ROMCmd, 8 );
		if ( ROMCmd[0] is 0xC0 or 0xC1 )
			SectorPos = 0;
		else
			base.ROMCommandStart( slot, cmd );
	}

	public override uint ROMCommandReceive()
	{
		if ( ResetState ) return 0;
		if ( CmdEncMode != 2 || ROMCmd[0] != 0xC0 ) return base.ROMCommandReceive();

		uint ret = NDS.Read32( SectorBuffer, SectorPos );
		SectorPos = (SectorPos + 4) & 0x1FF;
		return ret;
	}

	public override void ROMCommandTransmit( uint val )
	{
		if ( ResetState ) return;
		if ( CmdEncMode != 2 || ROMCmd[0] != 0xC1 ) return;

		NDS.Write32( SectorBuffer, SectorPos, val );
		SectorPos = (SectorPos + 4) & 0x1FF;
	}

	public override void DoSavestate( Savestate file )
	{
		base.DoSavestate( file );

		file.VarArray( SectorBuffer );
		file.Var( ref SectorPos );
	}
}
