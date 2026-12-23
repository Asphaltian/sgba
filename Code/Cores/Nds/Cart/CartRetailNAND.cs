namespace Emulotl.Nds;

public sealed class CartRetailNAND : CartRetail
{
	private const uint WindowSize = 0x20000;

	private uint SRAMBase;
	private uint SRAMWindow;

	private readonly byte[] SRAMWriteBuffer = new byte[0x800];
	private uint SRAMWritePos;
	private uint SRAMWriteLen;

	private readonly byte[] SRAMID = new byte[0x30];

	public CartRetailNAND( byte[] rom, uint chipid, uint savememtype, NdsSaveData save ) : base( rom, chipid, false, savememtype, save )
	{
		BuildSRAMID();
	}

	public override void Reset()
	{
		base.Reset();

		SRAMAddr = 0;
		SRAMStatus = 0x20;
		SRAMWindow = 0;

		SRAMBase = (uint)NDS.Read16( ROM, 0x96 ) << 17;

		Array.Clear( SRAMWriteBuffer );
	}

	private bool WindowInSRAM => SRAMWindow >= SRAMBase && SRAMWindow < SRAMBase + SRAMLength;
	private bool AddrInWindow( uint addr ) => addr >= SRAMWindow && addr < SRAMWindow + WindowSize;

	private uint SRAMRead32()
	{
		uint addr = (SRAMAddr - SRAMBase) & (SRAMLength - 1);

		uint addrhi = addr & ~0xFFFu;
		uint addrlo = addr & 0xFFF;

		uint ret = ReadWrapped( SRAM, addrhi, ref addrlo );

		SRAMAddr = SRAMBase + (addrhi | addrlo);
		return ret;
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

		switch ( ROMCmd[0] )
		{
			case 0x81:
				if ( (SRAMStatus & (1 << 4)) != 0 && WindowInSRAM )
				{
					uint addr = ROMCmdAddr;
					if ( AddrInWindow( addr ) && SRAMAddr == 0 )
						SRAMAddr = addr;
				}
				else
				{
					SRAMAddr = 0;
				}
				return;

			case 0x82:
				CommitWrite();
				return;

			case 0x84:
				SRAMAddr = 0;
				SRAMWritePos = 0;
				return;

			case 0x85:
				if ( SRAMWindow != 0 )
				{
					SRAMStatus |= 1 << 4;
					SRAMWritePos = 0;
				}
				return;

			case 0x8B:
				SRAMWindow = 0;
				return;

			case 0x94:
				ROMAddr = 0;
				return;

			case 0xB2:
				SRAMWindow = (uint)((ROMCmd[1] << 24) | ((ROMCmd[2] & 0xFE) << 16));
				return;

			case 0xB7:
				if ( SRAMWindow == 0 )
				{
					base.ROMCommandStart( slot, cmd );
				}
				else
				{
					uint addr = ROMCmdAddr;
					SRAMAddr = WindowInSRAM && AddrInWindow( addr ) ? addr : 0;
				}
				return;

			default:
				base.ROMCommandStart( slot, cmd );
				return;
		}
	}

	private void CommitWrite()
	{
		if ( SRAMAddr != 0 && SRAMWriteLen != 0 )
		{
			if ( SRAMLength != 0 && SRAMAddr < SRAMBase + SRAMLength - WindowSize )
			{
				uint offset = SRAMAddr - SRAMBase;
				uint len = Math.Min( 0x800, SRAMLength - offset );
				Array.Copy( SRAMWriteBuffer, 0, SRAM, offset, len );
				Array.Copy( SRAMWriteBuffer, len, SRAM, 0, 0x800 - len );
				WriteSave();
			}

			SRAMAddr = 0;
			SRAMWritePos = 0;
			SRAMWriteLen = 0;
		}

		SRAMStatus = (byte)(SRAMStatus & ~(1 << 4));
	}

	public override uint ROMCommandReceive()
	{
		if ( ResetState ) return 0;
		if ( CmdEncMode != 2 ) return base.ROMCommandReceive();

		switch ( ROMCmd[0] )
		{
			case 0x94:
				{
					if ( ROMAddr >= 0x30 )
						return 0;

					uint ret = NDS.Read32( SRAMID, ROMAddr );
					ROMAddr += 4;
					return ret;
				}

			case 0xB7:
				if ( SRAMWindow == 0 )
				{
					if ( ROMAddr >= SRAMBase && ROMAddr < SRAMBase + SRAMLength )
						return 0xFFFFFFFF;

					return base.ROMCommandReceive();
				}

				return SRAMAddr == 0 ? 0xFFFFFFFF : SRAMRead32();

			case 0xD6:
				return SRAMStatus * 0x01010101u;

			default:
				return base.ROMCommandReceive();
		}
	}

	public override void ROMCommandTransmit( uint val )
	{
		if ( ResetState ) return;
		if ( CmdEncMode != 2 || ROMCmd[0] != 0x81 || SRAMAddr == 0 ) return;

		NDS.Write32( SRAMWriteBuffer, SRAMWritePos, val );

		SRAMWritePos += 4;
		SRAMWritePos &= 0x7FF;
		if ( SRAMWriteLen < 0x800 )
			SRAMWriteLen += 4;
	}

	private void BuildSRAMID()
	{
		if ( SRAMLength <= 0x20000 )
			return;

		Array.Fill( SRAM, (byte)0xFF, (int)SRAMLength - 0x20000, 0x20000 );

		byte[] iddata = [0xEC, 0x00, 0x9E, 0xA1, 0x51, 0x65, 0x34, 0x35, 0x30, 0x35, 0x30, 0x31, 0x19, 0x19, 0x02, 0x0A];
		Array.Copy( iddata, 0, SRAM, SRAMLength - 0x800, iddata.Length );

		SRAMID[0] = 0xEC;
		SRAMID[1] = 0xF1;
		SRAMID[2] = 0x00;
		SRAMID[3] = 0x95;
		SRAMID[4] = 0x40;
		Array.Copy( iddata, 0, SRAMID, 0x18, iddata.Length );
	}

	public override void DoSavestate( Savestate file )
	{
		base.DoSavestate( file );

		file.Var( ref SRAMBase );
		file.Var( ref SRAMWindow );
		file.VarArray( SRAMWriteBuffer );
		file.Var( ref SRAMWritePos );
		file.Var( ref SRAMWriteLen );

		if ( !file.Saving )
			BuildSRAMID();
	}
}
