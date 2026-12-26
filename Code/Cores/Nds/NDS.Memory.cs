using System.Buffers.Binary;

namespace Emulotl.Nds;

public sealed partial class NDS
{
	public byte[] ARM9BIOS = new byte[0x1000];
	public byte[] ARM7BIOS = new byte[NdsConstants.Arm7BiosSize];

	public uint MainRAMMask = NdsConstants.MainRamSize - 1;
	public byte WRAMCnt;
	internal MemRegion SWRAM_ARM9;
	internal MemRegion SWRAM_ARM7;

	public ushort[] ExMemCnt = new ushort[2];
	public ushort WifiWaitCnt;
	public ushort PowerControl9;
	public ushort PowerControl7;
	public uint ARM7BIOSProt;
	public byte PostFlag9;
	public byte PostFlag7;

	private void ResetMemory()
	{
		MainRAMMask = NdsConstants.MainRamSize - 1;

		Array.Clear( ARM9BIOS );
		Array.Clear( ARM7BIOS );

		Array.Copy( FreeBIOS.NtrArm9, ARM9BIOS, FreeBIOS.NtrArm9.Length );
		Array.Copy( FreeBIOS.NtrArm7, ARM7BIOS, FreeBIOS.NtrArm7.Length );

		PowerControl9 = 0;
		PowerControl7 = 0;
		ARM7BIOSProt = 0;
		PostFlag9 = 0;
		PostFlag7 = 0;

		WRAMCnt = 0xFF;
		MapSharedWRAM( 0 );

		ExMemCnt[0] = 0x6000;
		ExMemCnt[1] = 0x6000;
		SetGBASlotTimings();

		WifiWaitCnt = 0xFFFF;
		SetWifiWaitCnt( 0 );
	}

	public void MapSharedWRAM( byte val )
	{
		if ( val == WRAMCnt )
			return;

		WRAMCnt = val;

		switch ( WRAMCnt & 0x3 )
		{
			case 0:
				SWRAM_ARM9 = new MemRegion { Mem = SharedWRAM, Offset = 0, Mask = 0x7FFF };
				SWRAM_ARM7 = default;
				break;
			case 1:
				SWRAM_ARM9 = new MemRegion { Mem = SharedWRAM, Offset = 0x4000, Mask = 0x3FFF };
				SWRAM_ARM7 = new MemRegion { Mem = SharedWRAM, Offset = 0, Mask = 0x3FFF };
				break;
			case 2:
				SWRAM_ARM9 = new MemRegion { Mem = SharedWRAM, Offset = 0, Mask = 0x3FFF };
				SWRAM_ARM7 = new MemRegion { Mem = SharedWRAM, Offset = 0x4000, Mask = 0x3FFF };
				break;
			case 3:
				SWRAM_ARM9 = default;
				SWRAM_ARM7 = new MemRegion { Mem = SharedWRAM, Offset = 0, Mask = 0x7FFF };
				break;
		}

		JIT.InvalidateRegion( 0x03 );
	}

	public void GetARM9CodeMem( uint addr, ref MemRegion region )
	{
		if ( (addr & 0xFFFFF000) == 0xFFFF0000 )
		{
			region.Mem = ARM9BIOS;
			region.Offset = 0;
			region.Mask = 0xFFF;
			return;
		}

		switch ( addr & 0xFF000000 )
		{
			case 0x02000000:
				region.Mem = MainRAM;
				region.Offset = 0;
				region.Mask = MainRAMMask;
				return;
			case 0x03000000:
				region = SWRAM_ARM9;
				return;
			default:
				region.Mem = null;
				return;
		}
	}

	public void GetARM7CodeMem( uint addr, ref MemRegion region )
	{
		switch ( addr & 0xFF800000 )
		{
			case 0x02000000:
			case 0x02800000:
				region.Mem = MainRAM;
				region.Offset = 0;
				region.Mask = MainRAMMask;
				return;
			case 0x03000000:
				if ( SWRAM_ARM7.Mem != null )
				{
					region = SWRAM_ARM7;
				}
				else
				{
					region.Mem = ARM7WRAM;
					region.Offset = 0;
					region.Mask = NdsConstants.Arm7WramSize - 1;
				}
				return;
			case 0x03800000:
				region.Mem = ARM7WRAM;
				region.Offset = 0;
				region.Mask = NdsConstants.Arm7WramSize - 1;
				return;
			default:
				region.Mem = null;
				return;
		}
	}

	private void SetExMemCnt( uint cpu, ushort val, ushort mask )
	{
		val &= mask;

		if ( cpu == 0 )
		{
			ushort oldval = ExMemCnt[0];

			ExMemCnt[0] = (ushort)((ExMemCnt[0] & (~mask | 0x6000)) | (val & 0x88FF));
			ExMemCnt[1] = (ushort)((ExMemCnt[0] & 0xFF80) | (ExMemCnt[1] & 0x007F));
			int diff = oldval ^ ExMemCnt[0];

			if ( (diff & 0xFF) != 0 )
				SetGBASlotTimings();

			if ( (diff & (1 << 11)) != 0 )
				CartSlot.SetCPUSelect( (uint)((ExMemCnt[0] >> 11) & 0x1) );
		}
		else
		{
			if ( (mask & 0xFF) == 0 )
				return;

			ushort oldval = ExMemCnt[1];
			ExMemCnt[1] = (ushort)((ExMemCnt[1] & 0xFF80) | (val & 0x007F));

			if ( ((oldval ^ ExMemCnt[1]) & 0xFF) != 0 )
				SetGBASlotTimings();
		}
	}

	private bool GBASlotSelected( uint cpu ) => ((ExMemCnt[0] >> 7) & 0x1) == cpu;

	private uint GBASlotRead8( uint cpu, uint addr )
	{
		if ( !GBASlotSelected( cpu ) ) return 0;
		if ( (addr & 0x0E000000) == 0x0A000000 ) return 0xFF;
		return (uint)(GBACartSlot.ROMRead( addr & ~1u ) >> (int)((addr & 1) * 8)) & 0xFF;
	}

	private uint GBASlotRead16( uint cpu, uint addr )
	{
		if ( !GBASlotSelected( cpu ) ) return 0;
		if ( (addr & 0x0E000000) == 0x0A000000 ) return 0xFFFF;
		return GBACartSlot.ROMRead( addr );
	}

	private uint GBASlotRead32( uint cpu, uint addr )
	{
		if ( !GBASlotSelected( cpu ) ) return 0;
		if ( (addr & 0x0E000000) == 0x0A000000 ) return 0xFFFFFFFF;
		return GBACartSlot.ROMRead( addr ) | ((uint)GBACartSlot.ROMRead( addr + 2 ) << 16);
	}

	private void GBASlotWrite16( uint cpu, uint addr, ushort val )
	{
		if ( GBASlotSelected( cpu ) )
			GBACartSlot.ROMWrite( addr, val );
	}

	private void GBASlotWrite32( uint cpu, uint addr, uint val )
	{
		GBASlotWrite16( cpu, addr, (ushort)val );
		GBASlotWrite16( cpu, addr + 2, (ushort)(val >> 16) );
	}

	private bool WifiPowered => (PowerControl7 & (1 << 1)) != 0;

	internal static ushort Read16( byte[] mem, uint offset ) => BinaryPrimitives.ReadUInt16LittleEndian( mem.AsSpan( (int)offset ) );
	internal static uint Read32( byte[] mem, uint offset ) => BinaryPrimitives.ReadUInt32LittleEndian( mem.AsSpan( (int)offset ) );
	internal static void Write16( byte[] mem, uint offset, ushort val ) => BinaryPrimitives.WriteUInt16LittleEndian( mem.AsSpan( (int)offset ), val );
	internal static void Write32( byte[] mem, uint offset, uint val ) => BinaryPrimitives.WriteUInt32LittleEndian( mem.AsSpan( (int)offset ), val );

	private void WriteCode8( JitMemory code, byte[] mem, uint offset, byte val ) { JIT.Written( code, offset ); mem[offset] = val; }
	private void WriteCode16( JitMemory code, byte[] mem, uint offset, ushort val ) { JIT.Written( code, offset ); Write16( mem, offset, val ); }
	private void WriteCode32( JitMemory code, byte[] mem, uint offset, uint val ) { JIT.Written( code, offset ); Write32( mem, offset, val ); }

	byte IMemoryBus.Read8( uint address ) => ARM9Read8( address );
	ushort IMemoryBus.Read16( uint address ) => ARM9Read16( address );
	uint IMemoryBus.Read32( uint address ) => ARM9Read32( address );
	void IMemoryBus.Write8( uint address, byte value ) => ARM9Write8( address, value );
	void IMemoryBus.Write16( uint address, ushort value ) => ARM9Write16( address, value );
	void IMemoryBus.Write32( uint address, uint value ) => ARM9Write32( address, value );

	public byte ARM9Read8( uint addr )
	{
		if ( (addr & 0xFFFFF000) == 0xFFFF0000 )
			return ARM9BIOS[addr & 0xFFF];

		switch ( addr & 0xFF000000 )
		{
			case 0x02000000: return MainRAM[addr & MainRAMMask];
			case 0x03000000: return SWRAM_ARM9.Mem != null ? SWRAM_ARM9.Mem[SWRAM_ARM9.Offset + (addr & SWRAM_ARM9.Mask)] : (byte)0;
			case 0x04000000: return ARM9IORead8( addr );
			case 0x05000000: return PaletteEnabled9( addr ) ? (byte)GPU.ReadPalette( addr, 1 ) : (byte)0;
			case 0x06000000: return (byte)ReadVRAM9( addr, 1 );
			case 0x07000000: return PaletteEnabled9( addr ) ? (byte)GPU.ReadOAM( addr, 1 ) : (byte)0;
			case 0x08000000:
			case 0x09000000:
			case 0x0A000000: return (byte)GBASlotRead8( 0, addr );
		}
		return 0;
	}

	private uint ReadVRAM9( uint addr, int bytes )
	{
		switch ( addr & 0x00E00000 )
		{
			case 0x00000000: GPU.SyncVRAM_ABG( addr, false ); return GPU.ReadVRAM_ABG( addr, bytes );
			case 0x00200000: GPU.SyncVRAM_BBG( addr, false ); return GPU.ReadVRAM_BBG( addr, bytes );
			case 0x00400000: GPU.SyncVRAM_AOBJ( addr, false ); return GPU.ReadVRAM_AOBJ( addr, bytes );
			case 0x00600000: GPU.SyncVRAM_BOBJ( addr, false ); return GPU.ReadVRAM_BOBJ( addr, bytes );
			default: GPU.SyncVRAM_LCDC( addr, false ); return GPU.ReadVRAM_LCDC( addr, bytes );
		}
	}

	private void WriteVRAM9( uint addr, uint val, int bytes )
	{
		switch ( addr & 0x00E00000 )
		{
			case 0x00000000: GPU.SyncVRAM_ABG( addr, true ); GPU.WriteVRAM_ABG( addr, val, bytes ); return;
			case 0x00200000: GPU.SyncVRAM_BBG( addr, true ); GPU.WriteVRAM_BBG( addr, val, bytes ); return;
			case 0x00400000: GPU.SyncVRAM_AOBJ( addr, true ); GPU.WriteVRAM_AOBJ( addr, val, bytes ); return;
			case 0x00600000: GPU.SyncVRAM_BOBJ( addr, true ); GPU.WriteVRAM_BOBJ( addr, val, bytes ); return;
			default: GPU.SyncVRAM_LCDC( addr, true ); GPU.WriteVRAM_LCDC( addr, val, bytes ); return;
		}
	}

	public ushort ARM9Read16( uint addr )
	{
		addr &= ~0x1u;
		if ( (addr & 0xFFFFF000) == 0xFFFF0000 )
			return Read16( ARM9BIOS, addr & 0xFFF );

		switch ( addr & 0xFF000000 )
		{
			case 0x02000000: return Read16( MainRAM, addr & MainRAMMask );
			case 0x03000000: return SWRAM_ARM9.Mem != null ? Read16( SWRAM_ARM9.Mem, SWRAM_ARM9.Offset + (addr & SWRAM_ARM9.Mask) ) : (ushort)0;
			case 0x04000000: return ARM9IORead16( addr );
			case 0x05000000: return PaletteEnabled9( addr ) ? (ushort)GPU.ReadPalette( addr, 2 ) : (ushort)0;
			case 0x06000000: return (ushort)ReadVRAM9( addr, 2 );
			case 0x07000000: return PaletteEnabled9( addr ) ? (ushort)GPU.ReadOAM( addr, 2 ) : (ushort)0;
			case 0x08000000:
			case 0x09000000:
			case 0x0A000000: return (ushort)GBASlotRead16( 0, addr );
		}
		return 0;
	}

	public uint ARM9Read32( uint addr )
	{
		addr &= ~0x3u;
		if ( (addr & 0xFFFFF000) == 0xFFFF0000 )
			return Read32( ARM9BIOS, addr & 0xFFF );

		switch ( addr & 0xFF000000 )
		{
			case 0x02000000: return Read32( MainRAM, addr & MainRAMMask );
			case 0x03000000: return SWRAM_ARM9.Mem != null ? Read32( SWRAM_ARM9.Mem, SWRAM_ARM9.Offset + (addr & SWRAM_ARM9.Mask) ) : 0;
			case 0x04000000: return ARM9IORead32( addr );
			case 0x05000000: return PaletteEnabled9( addr ) ? GPU.ReadPalette( addr, 4 ) : 0;
			case 0x06000000: return ReadVRAM9( addr, 4 );
			case 0x07000000: return PaletteEnabled9( addr ) ? GPU.ReadOAM( addr, 4 ) : 0;
			case 0x08000000:
			case 0x09000000:
			case 0x0A000000: return GBASlotRead32( 0, addr );
		}
		return 0;
	}

	public void ARM9Write8( uint addr, byte val )
	{
		switch ( addr & 0xFF000000 )
		{
			case 0x02000000: WriteCode8( JIT.MainRAM, MainRAM, addr & MainRAMMask, val ); return;
			case 0x03000000: if ( SWRAM_ARM9.Mem != null ) WriteCode8( JIT.SharedWRAM, SWRAM_ARM9.Mem, SWRAM_ARM9.Offset + (addr & SWRAM_ARM9.Mask), val ); return;
			case 0x04000000: ARM9IOWrite8( addr, val ); return;
		}
	}

	public void ARM9Write16( uint addr, ushort val )
	{
		addr &= ~0x1u;
		switch ( addr & 0xFF000000 )
		{
			case 0x02000000: WriteCode16( JIT.MainRAM, MainRAM, addr & MainRAMMask, val ); return;
			case 0x03000000: if ( SWRAM_ARM9.Mem != null ) WriteCode16( JIT.SharedWRAM, SWRAM_ARM9.Mem, SWRAM_ARM9.Offset + (addr & SWRAM_ARM9.Mask), val ); return;
			case 0x04000000: ARM9IOWrite16( addr, val ); return;
			case 0x05000000: if ( PaletteEnabled9( addr ) ) GPU.WritePalette( addr, val, 2 ); return;
			case 0x06000000: WriteVRAM9( addr, val, 2 ); return;
			case 0x07000000: if ( PaletteEnabled9( addr ) ) GPU.WriteOAM( addr, val, 2 ); return;
			case 0x08000000:
			case 0x09000000: GBASlotWrite16( 0, addr, val ); return;
		}
	}

	public void ARM9Write32( uint addr, uint val )
	{
		addr &= ~0x3u;
		switch ( addr & 0xFF000000 )
		{
			case 0x02000000:
				WriteCode32( JIT.MainRAM, MainRAM, addr & MainRAMMask, val ); return;
			case 0x03000000: if ( SWRAM_ARM9.Mem != null ) WriteCode32( JIT.SharedWRAM, SWRAM_ARM9.Mem, SWRAM_ARM9.Offset + (addr & SWRAM_ARM9.Mask), val ); return;
			case 0x04000000: ARM9IOWrite32( addr, val ); return;
			case 0x05000000: if ( PaletteEnabled9( addr ) ) GPU.WritePalette( addr, val, 4 ); return;
			case 0x06000000: WriteVRAM9( addr, val, 4 ); return;
			case 0x07000000: if ( PaletteEnabled9( addr ) ) GPU.WriteOAM( addr, val, 4 ); return;
			case 0x08000000:
			case 0x09000000: GBASlotWrite32( 0, addr, val ); return;
		}
	}

	private bool PaletteEnabled9( uint addr ) => (PowerControl9 & ((addr & 0x400) != 0 ? (1u << 9) : (1u << 1))) != 0;

	public byte ARM7Read8( uint addr )
	{
		if ( addr < 0x00004000 )
		{
			if ( ARM7.R[15] >= 0x00004000 ) return 0xFF;
			if ( addr < ARM7BIOSProt && ARM7.R[15] >= ARM7BIOSProt ) return 0xFF;
			return ARM7BIOS[addr];
		}

		switch ( addr & 0xFF800000 )
		{
			case 0x02000000:
			case 0x02800000: return MainRAM[addr & MainRAMMask];
			case 0x03000000: return SWRAM_ARM7.Mem != null ? SWRAM_ARM7.Mem[SWRAM_ARM7.Offset + (addr & SWRAM_ARM7.Mask)] : ARM7WRAM[addr & (NdsConstants.Arm7WramSize - 1)];
			case 0x03800000: return ARM7WRAM[addr & (NdsConstants.Arm7WramSize - 1)];
			case 0x04000000: return ARM7IORead8( addr );
			case 0x04800000: return addr < 0x04810000 && WifiPowered ? (byte)(Wifi.Read( addr & ~1u ) >> (int)((addr & 1) * 8)) : (byte)0;
			case 0x06000000:
			case 0x06800000: return (byte)GPU.ReadVRAM_ARM7( addr, 1 );
			case 0x08000000:
			case 0x08800000:
			case 0x09000000:
			case 0x09800000:
			case 0x0A000000:
			case 0x0A800000: return (byte)GBASlotRead8( 1, addr );
		}
		return 0;
	}

	public ushort ARM7Read16( uint addr )
	{
		addr &= ~0x1u;
		if ( addr < 0x00004000 )
		{
			if ( ARM7.R[15] >= 0x00004000 ) return 0xFFFF;
			if ( addr < ARM7BIOSProt && ARM7.R[15] >= ARM7BIOSProt ) return 0xFFFF;
			return Read16( ARM7BIOS, addr );
		}

		switch ( addr & 0xFF800000 )
		{
			case 0x02000000:
			case 0x02800000: return Read16( MainRAM, addr & MainRAMMask );
			case 0x03000000:
				return SWRAM_ARM7.Mem != null
					? Read16( SWRAM_ARM7.Mem, SWRAM_ARM7.Offset + (addr & SWRAM_ARM7.Mask) )
					: Read16( ARM7WRAM, addr & (NdsConstants.Arm7WramSize - 1) );
			case 0x03800000: return Read16( ARM7WRAM, addr & (NdsConstants.Arm7WramSize - 1) );
			case 0x04000000: return ARM7IORead16( addr );
			case 0x04800000: return addr < 0x04810000 && WifiPowered ? Wifi.Read( addr ) : (ushort)0;
			case 0x06000000:
			case 0x06800000: return (ushort)GPU.ReadVRAM_ARM7( addr, 2 );
			case 0x08000000:
			case 0x08800000:
			case 0x09000000:
			case 0x09800000:
			case 0x0A000000:
			case 0x0A800000: return (ushort)GBASlotRead16( 1, addr );
		}
		return 0;
	}

	public uint ARM7Read32( uint addr )
	{
		addr &= ~0x3u;
		if ( addr < 0x00004000 )
		{
			if ( ARM7.R[15] >= 0x00004000 ) return 0xFFFFFFFF;
			if ( addr < ARM7BIOSProt && ARM7.R[15] >= ARM7BIOSProt ) return 0xFFFFFFFF;
			return Read32( ARM7BIOS, addr );
		}

		switch ( addr & 0xFF800000 )
		{
			case 0x02000000:
			case 0x02800000: return Read32( MainRAM, addr & MainRAMMask );
			case 0x03000000:
				return SWRAM_ARM7.Mem != null
					? Read32( SWRAM_ARM7.Mem, SWRAM_ARM7.Offset + (addr & SWRAM_ARM7.Mask) )
					: Read32( ARM7WRAM, addr & (NdsConstants.Arm7WramSize - 1) );
			case 0x03800000: return Read32( ARM7WRAM, addr & (NdsConstants.Arm7WramSize - 1) );
			case 0x04000000: return ARM7IORead32( addr );
			case 0x04800000: return addr < 0x04810000 && WifiPowered ? (uint)(Wifi.Read( addr ) | (Wifi.Read( addr + 2 ) << 16)) : 0u;
			case 0x06000000:
			case 0x06800000: return GPU.ReadVRAM_ARM7( addr, 4 );
			case 0x08000000:
			case 0x08800000:
			case 0x09000000:
			case 0x09800000:
			case 0x0A000000:
			case 0x0A800000: return GBASlotRead32( 1, addr );
		}
		return 0;
	}

	public void ARM7Write8( uint addr, byte val )
	{
		switch ( addr & 0xFF800000 )
		{
			case 0x02000000:
			case 0x02800000: WriteCode8( JIT.MainRAM, MainRAM, addr & MainRAMMask, val ); return;
			case 0x03000000:
				if ( SWRAM_ARM7.Mem != null ) WriteCode8( JIT.SharedWRAM, SWRAM_ARM7.Mem, SWRAM_ARM7.Offset + (addr & SWRAM_ARM7.Mask), val );
				else WriteCode8( JIT.ARM7WRAM, ARM7WRAM, addr & (NdsConstants.Arm7WramSize - 1), val );
				return;
			case 0x03800000: WriteCode8( JIT.ARM7WRAM, ARM7WRAM, addr & (NdsConstants.Arm7WramSize - 1), val ); return;
			case 0x04000000: ARM7IOWrite8( addr, val ); return;
			case 0x06000000:
			case 0x06800000: GPU.WriteVRAM_ARM7( addr, val, 1 ); return;
		}
	}

	public void ARM7Write16( uint addr, ushort val )
	{
		addr &= ~0x1u;
		switch ( addr & 0xFF800000 )
		{
			case 0x02000000:
			case 0x02800000: WriteCode16( JIT.MainRAM, MainRAM, addr & MainRAMMask, val ); return;
			case 0x03000000:
				if ( SWRAM_ARM7.Mem != null ) WriteCode16( JIT.SharedWRAM, SWRAM_ARM7.Mem, SWRAM_ARM7.Offset + (addr & SWRAM_ARM7.Mask), val );
				else WriteCode16( JIT.ARM7WRAM, ARM7WRAM, addr & (NdsConstants.Arm7WramSize - 1), val );
				return;
			case 0x03800000: WriteCode16( JIT.ARM7WRAM, ARM7WRAM, addr & (NdsConstants.Arm7WramSize - 1), val ); return;
			case 0x04000000: ARM7IOWrite16( addr, val ); return;
			case 0x04800000: if ( addr < 0x04810000 && WifiPowered ) Wifi.Write( addr, val ); return;
			case 0x06000000:
			case 0x06800000: GPU.WriteVRAM_ARM7( addr, val, 2 ); return;
			case 0x08000000:
			case 0x08800000:
			case 0x09000000:
			case 0x09800000: GBASlotWrite16( 1, addr, val ); return;
		}
	}

	public void ARM7Write32( uint addr, uint val )
	{
		addr &= ~0x3u;
		switch ( addr & 0xFF800000 )
		{
			case 0x02000000:
			case 0x02800000:
				WriteCode32( JIT.MainRAM, MainRAM, addr & MainRAMMask, val ); return;
			case 0x03000000:
				if ( SWRAM_ARM7.Mem != null ) WriteCode32( JIT.SharedWRAM, SWRAM_ARM7.Mem, SWRAM_ARM7.Offset + (addr & SWRAM_ARM7.Mask), val );
				else WriteCode32( JIT.ARM7WRAM, ARM7WRAM, addr & (NdsConstants.Arm7WramSize - 1), val );
				return;
			case 0x03800000:
				WriteCode32( JIT.ARM7WRAM, ARM7WRAM, addr & (NdsConstants.Arm7WramSize - 1), val ); return;
			case 0x04000000: ARM7IOWrite32( addr, val ); return;
			case 0x04800000: if ( addr < 0x04810000 && WifiPowered ) { Wifi.Write( addr, (ushort)val ); Wifi.Write( addr + 2, (ushort)(val >> 16) ); } return;
			case 0x06000000:
			case 0x06800000: GPU.WriteVRAM_ARM7( addr, val, 4 ); return;
			case 0x08000000:
			case 0x08800000:
			case 0x09000000:
			case 0x09800000: GBASlotWrite32( 1, addr, val ); return;
		}
	}
}
