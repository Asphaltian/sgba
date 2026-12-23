namespace Emulotl.Nds;

public class CartCommon
{
	public readonly byte[] ROM;
	public readonly uint ID;

	protected readonly uint ROMMask;
	protected readonly bool IsDSi;
	protected readonly uint DSiBase;
	protected bool LenientAddressing;

	protected bool ResetState;
	protected uint CmdEncMode;
	protected readonly byte[] ROMCmd = new byte[8];
	protected uint ROMAddr;
	private bool DSiMode;

	public uint GameCode => NDS.Read32( ROM, 0x0C );
	public uint ARM9ROMOffset => NDS.Read32( ROM, 0x20 );

	protected uint ROMCmdAddr => (uint)((ROMCmd[1] << 24) | (ROMCmd[2] << 16) | (ROMCmd[3] << 8) | ROMCmd[4]);

	protected CartCommon( byte[] rom, uint chipid, bool badDSiDump )
	{
		ROM = rom;
		ID = chipid;
		ROMMask = (uint)rom.Length - 1;
		IsDSi = (rom[0x12] & 0x02) != 0 && !badDSiDump;
		DSiBase = (uint)NDS.Read16( rom, 0x92 ) << 19;
	}

	public static CartCommon Parse( byte[] rom, NdsSaveData save )
	{
		if ( rom == null || rom.Length < 0x1000 || rom.Length > 512 * 1024 * 1024 )
			return null;

		uint romsize = 1;
		while ( romsize < rom.Length )
			romsize <<= 1;
		if ( romsize != rom.Length )
			Array.Resize( ref rom, (int)romsize );

		uint arm9off = NDS.Read32( rom, 0x20 ), arm9size = NDS.Read32( rom, 0x2C );
		uint arm7off = NDS.Read32( rom, 0x30 ), arm7size = NDS.Read32( rom, 0x3C );
		if ( arm9off < 0x200 || (ulong)arm9off + arm9size > romsize ) return null;
		if ( arm7off < 0x200 || (ulong)arm7off + arm7size > romsize ) return null;

		bool dsi = (rom[0x12] & 0x02) != 0;
		bool badDSiDump = false;
		if ( dsi && NDS.Read32( rom, 0x1B0 ) == 0 )
		{
			badDSiDump = true;
			dsi = false;
		}

		uint gamecode = NDS.Read32( rom, 0x0C );
		bool homebrew = arm9off < 0x4000 || gamecode == 0x23232323;

		if ( !NdsRomList.ReadROMParams( gamecode, out uint savememtype ) )
			savememtype = homebrew ? 0u : 2u;

		uint cartid = 0x000000C2;
		if ( romsize >= 1024 * 1024 && romsize <= 128 * 1024 * 1024 )
			cartid |= ((romsize >> 20) - 1) << 8;
		else
			cartid |= (0x100 - (romsize >> 28)) << 8;

		if ( savememtype >= 8 && savememtype <= 10 )
			cartid |= 0x08000000;
		if ( dsi )
			cartid |= 0x40000000;

		if ( homebrew )
			return new CartHomebrew( rom, cartid );
		if ( (cartid & 0x08000000) != 0 )
			return new CartRetailNAND( rom, cartid, savememtype, save );
		if ( (gamecode & 0xFF) == 'I' )
			return new CartRetailIR( rom, cartid, badDSiDump, savememtype, save );
		if ( (gamecode & 0xFFFFFF) == 0x505A55 )
			return new CartRetailBT( rom, cartid, savememtype, save );

		return new CartRetail( rom, cartid, badDSiDump, savememtype, save );
	}

	public virtual void Reset()
	{
		ResetState = false;
		SetResetState( true );
	}

	public void SetupDirectBoot()
	{
		CmdEncMode = 2;
		DSiMode = false;
	}

	public void SetResetState( bool reset )
	{
		if ( reset == ResetState )
			return;

		CmdEncMode = 0;
		DSiMode = false;
		Array.Clear( ROMCmd );
		ROMAddr = 0;

		ResetState = reset;
	}

	private uint ROMRead32()
	{
		uint addrhi = ROMAddr & ROMMask & ~0xFFFu;
		uint addrlo = ROMAddr & 0xFFF;

		uint ret = ReadWrapped( ROM, addrhi, ref addrlo );

		ROMAddr = addrhi | addrlo;
		return ret;
	}

	protected static uint ReadWrapped( byte[] data, uint addrhi, ref uint addrlo )
	{
		uint ret;
		if ( (addrlo & 0x3) != 0 )
		{
			ret = data[addrhi | addrlo];
			addrlo = (addrlo + 1) & 0xFFF;
			ret |= (uint)data[addrhi | addrlo] << 8;
			addrlo = (addrlo + 1) & 0xFFF;
			ret |= (uint)data[addrhi | addrlo] << 16;
			addrlo = (addrlo + 1) & 0xFFF;
			ret |= (uint)data[addrhi | addrlo] << 24;
			addrlo = (addrlo + 1) & 0xFFF;
		}
		else
		{
			ret = NDS.Read32( data, addrhi | addrlo );
			addrlo = (addrlo + 4) & 0xFFF;
		}

		return ret;
	}

	public virtual void ROMCommandStart( NDSCartSlot slot, byte[] cmd )
	{
		if ( ResetState ) return;

		if ( CmdEncMode == 0 )
		{
			Array.Copy( cmd, ROMCmd, 8 );

			switch ( ROMCmd[0] )
			{
				case 0x00:
					ROMAddr = ROMCmdAddr & 0xFFF;
					return;

				case 0x3C:
					CmdEncMode = 1;
					slot.Key1_InitKeycode( GameCode, 2, 2 );
					DSiMode = false;
					return;

				case 0x3D:
					if ( IsDSi )
					{
						CmdEncMode = 1;
						slot.Key1_InitKeycode( GameCode, 1, 2 );
						DSiMode = true;
					}
					return;
			}
		}
		else if ( CmdEncMode == 1 )
		{
			slot.Key1_DecryptCommand( cmd, ROMCmd );

			switch ( ROMCmd[0] & 0xF0 )
			{
				case 0x20:
					ROMAddr = (uint)((ROMCmd[2] & 0xF0) << 8);
					if ( DSiMode )
					{
						ROMAddr -= 0x1000;
						ROMAddr += DSiBase;
					}
					return;

				case 0xA0:
					CmdEncMode = 2;
					return;
			}
		}
		else if ( CmdEncMode == 2 )
		{
			Array.Copy( cmd, ROMCmd, 8 );

			if ( ROMCmd[0] == 0xB7 )
			{
				ROMAddr = ROMCmdAddr & ROMMask;

				if ( !LenientAddressing )
				{
					if ( ROMAddr < 0x8000 )
						ROMAddr = 0x8000 + (ROMAddr & 0x1FF);

					if ( IsDSi && ROMAddr >= DSiBase && (!DSiMode || ROMAddr < DSiBase + 0x3000) )
						ROMAddr = 0x8000 + (ROMAddr & 0x1FF);
				}
			}
		}
	}

	public virtual uint ROMCommandReceive()
	{
		if ( ResetState ) return 0;

		if ( CmdEncMode == 0 )
		{
			switch ( ROMCmd[0] )
			{
				case 0x9F: return 0xFFFFFFFF;
				case 0x00: return ROMRead32();
				case 0x90: return ID;
			}
		}
		else if ( CmdEncMode == 1 )
		{
			switch ( ROMCmd[0] & 0xF0 )
			{
				case 0x10: return ID;
				case 0x20: return ROMRead32();
			}
		}
		else if ( CmdEncMode == 2 )
		{
			switch ( ROMCmd[0] )
			{
				case 0xB7: return ROMRead32();
				case 0xB8: return ID;
			}
		}

		return 0;
	}

	public virtual void ROMCommandTransmit( uint val ) { }
	public virtual void ROMCommandFinish() { }

	public virtual void SPISelect() { }
	public virtual void SPIRelease() { }
	public virtual byte SPITransmitReceive( byte val ) => 0xFF;

	public virtual void DoSavestate( Savestate file )
	{
		file.Section( "NDCS" );

		file.Var( ref ResetState );
		file.Var( ref CmdEncMode );
		file.Var( ref DSiMode );
		file.VarArray( ROMCmd );
		file.Var( ref ROMAddr );
	}
}
