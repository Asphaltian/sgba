namespace Emulotl.Nds;

public sealed partial class NDS
{
	private static bool IsGPU2DA( uint addr ) => addr >= 0x04000000 && addr < 0x04000060;
	private static bool IsGPU2DB( uint addr ) => addr >= 0x04001000 && addr < 0x04001060;
	private static bool IsGPU3D( uint addr ) => addr >= 0x04000320 && addr < 0x040006A4;
	private static bool IsSPU( uint addr ) => addr >= 0x04000400 && addr < 0x04000520;

	public byte ARM9IORead8( uint addr )
	{
		switch ( addr )
		{
			case 0x04000004: return (byte)GPU.DispStat[0];
			case 0x04000005: return (byte)(GPU.DispStat[0] >> 8);
			case 0x04000006: return (byte)GPU.VCount;
			case 0x04000007: return (byte)(GPU.VCount >> 8);

			case 0x04000064 or 0x04000065 or 0x04000066 or 0x04000067 or 0x0400006C or 0x0400006D or 0x0400106C or 0x0400106D:
				return GPU.Read8( addr );

			case 0x04000130: return (byte)KeyInput;
			case 0x04000131: return (byte)(KeyInput >> 8);
			case 0x04000132: return (byte)KeyCnt[0];
			case 0x04000133: return (byte)(KeyCnt[0] >> 8);

			case 0x04000180: return (byte)IPCSync9;
			case 0x04000181: return (byte)(IPCSync9 >> 8);

			case 0x040001A0: return (byte)CartSlot.Interfaces[0].SPICnt;
			case 0x040001A1: return (byte)(CartSlot.Interfaces[0].SPICnt >> 8);
			case 0x040001A2: return CartSlot.Interfaces[0].ReadSPIData();
			case 0x040001A4: return (byte)CartSlot.Interfaces[0].ROMCnt;
			case 0x040001A5: return (byte)(CartSlot.Interfaces[0].ROMCnt >> 8);
			case 0x040001A6: return (byte)(CartSlot.Interfaces[0].ROMCnt >> 16);
			case 0x040001A7: return (byte)(CartSlot.Interfaces[0].ROMCnt >> 24);

			case 0x04000208: return (byte)IME[0];

			case >= 0x04000240 and <= 0x04000246: return GPU.VRAMCNT[addr - 0x04000240];
			case 0x04000247: return WRAMCnt;
			case 0x04000248: return GPU.VRAMCNT[7];
			case 0x04000249: return GPU.VRAMCNT[8];

			case 0x04000280: return (byte)DivCnt;
			case 0x04000281: return (byte)(DivCnt >> 8);
			case 0x04000290: return (byte)DivNumerator[0];
			case 0x04000291: return (byte)(DivNumerator[0] >> 8);
			case 0x04000292: return (byte)(DivNumerator[0] >> 16);
			case 0x04000293: return (byte)(DivNumerator[0] >> 24);
			case 0x04000294: return (byte)DivNumerator[1];
			case 0x04000295: return (byte)(DivNumerator[1] >> 8);
			case 0x04000296: return (byte)(DivNumerator[1] >> 16);
			case 0x04000297: return (byte)(DivNumerator[1] >> 24);
			case 0x04000298: return (byte)DivDenominator[0];
			case 0x04000299: return (byte)(DivDenominator[0] >> 8);
			case 0x0400029A: return (byte)(DivDenominator[0] >> 16);
			case 0x0400029B: return (byte)(DivDenominator[0] >> 24);
			case 0x0400029C: return (byte)DivDenominator[1];
			case 0x0400029D: return (byte)(DivDenominator[1] >> 8);
			case 0x0400029E: return (byte)(DivDenominator[1] >> 16);
			case 0x0400029F: return (byte)(DivDenominator[1] >> 24);
			case 0x040002A0: return (byte)DivQuotient[0];
			case 0x040002A1: return (byte)(DivQuotient[0] >> 8);
			case 0x040002A2: return (byte)(DivQuotient[0] >> 16);
			case 0x040002A3: return (byte)(DivQuotient[0] >> 24);
			case 0x040002A4: return (byte)DivQuotient[1];
			case 0x040002A5: return (byte)(DivQuotient[1] >> 8);
			case 0x040002A6: return (byte)(DivQuotient[1] >> 16);
			case 0x040002A7: return (byte)(DivQuotient[1] >> 24);
			case 0x040002A8: return (byte)DivRemainder[0];
			case 0x040002A9: return (byte)(DivRemainder[0] >> 8);
			case 0x040002AA: return (byte)(DivRemainder[0] >> 16);
			case 0x040002AB: return (byte)(DivRemainder[0] >> 24);
			case 0x040002AC: return (byte)DivRemainder[1];
			case 0x040002AD: return (byte)(DivRemainder[1] >> 8);
			case 0x040002AE: return (byte)(DivRemainder[1] >> 16);
			case 0x040002AF: return (byte)(DivRemainder[1] >> 24);
			case 0x040002B0: return (byte)SqrtCnt;
			case 0x040002B1: return (byte)(SqrtCnt >> 8);
			case 0x040002B4: return (byte)SqrtRes;
			case 0x040002B5: return (byte)(SqrtRes >> 8);
			case 0x040002B6: return (byte)(SqrtRes >> 16);
			case 0x040002B7: return (byte)(SqrtRes >> 24);
			case 0x040002B8: return (byte)SqrtVal[0];
			case 0x040002B9: return (byte)(SqrtVal[0] >> 8);
			case 0x040002BA: return (byte)(SqrtVal[0] >> 16);
			case 0x040002BB: return (byte)(SqrtVal[0] >> 24);
			case 0x040002BC: return (byte)SqrtVal[1];
			case 0x040002BD: return (byte)(SqrtVal[1] >> 8);
			case 0x040002BE: return (byte)(SqrtVal[1] >> 16);
			case 0x040002BF: return (byte)(SqrtVal[1] >> 24);

			case 0x04000300: return PostFlag9;
		}

		if ( IsGPU2DA( addr ) ) return GPU.GPU2D_A.Read8( addr );
		if ( IsGPU2DB( addr ) ) return GPU.GPU2D_B.Read8( addr );
		if ( IsGPU3D( addr ) ) return GPU3D.Read8( addr );
		return 0;
	}

	public ushort ARM9IORead16( uint addr )
	{
		switch ( addr )
		{
			case 0x04000004: return GPU.DispStat[0];
			case 0x04000006: return GPU.VCount;

			case 0x04000060: return GPU3D.Read16( addr );
			case 0x04000064 or 0x04000066 or 0x0400006C or 0x0400106C: return GPU.Read16( addr );

			case 0x040000B8: return (ushort)DMAs[0].Cnt;
			case 0x040000BA: return (ushort)(DMAs[0].Cnt >> 16);
			case 0x040000C4: return (ushort)DMAs[1].Cnt;
			case 0x040000C6: return (ushort)(DMAs[1].Cnt >> 16);
			case 0x040000D0: return (ushort)DMAs[2].Cnt;
			case 0x040000D2: return (ushort)(DMAs[2].Cnt >> 16);
			case 0x040000DC: return (ushort)DMAs[3].Cnt;
			case 0x040000DE: return (ushort)(DMAs[3].Cnt >> 16);

			case 0x040000E0: return (ushort)DMA9Fill[0];
			case 0x040000E2: return (ushort)(DMA9Fill[0] >> 16);
			case 0x040000E4: return (ushort)DMA9Fill[1];
			case 0x040000E6: return (ushort)(DMA9Fill[1] >> 16);
			case 0x040000E8: return (ushort)DMA9Fill[2];
			case 0x040000EA: return (ushort)(DMA9Fill[2] >> 16);
			case 0x040000EC: return (ushort)DMA9Fill[3];
			case 0x040000EE: return (ushort)(DMA9Fill[3] >> 16);

			case 0x04000100: return TimerGetCounter( 0 );
			case 0x04000102: return Timers[0].Cnt;
			case 0x04000104: return TimerGetCounter( 1 );
			case 0x04000106: return Timers[1].Cnt;
			case 0x04000108: return TimerGetCounter( 2 );
			case 0x0400010A: return Timers[2].Cnt;
			case 0x0400010C: return TimerGetCounter( 3 );
			case 0x0400010E: return Timers[3].Cnt;

			case 0x04000130: return (ushort)KeyInput;
			case 0x04000132: return KeyCnt[0];

			case 0x04000180: return IPCSync9;
			case 0x04000184: return IPCFIFOStatus( IPCFIFOCnt9, IPCFIFO9, IPCFIFO7 );

			case 0x040001A0: return CartSlot.Interfaces[0].SPICnt;
			case 0x040001A2: return CartSlot.Interfaces[0].ReadSPIData();
			case 0x040001A4: return (ushort)CartSlot.Interfaces[0].ROMCnt;
			case 0x040001A6: return (ushort)(CartSlot.Interfaces[0].ROMCnt >> 16);

			case 0x04000204: return ExMemCnt[0];
			case 0x04000208: return (ushort)IME[0];
			case 0x04000210: return (ushort)IE[0];
			case 0x04000212: return (ushort)(IE[0] >> 16);
			case 0x04000214: return (ushort)IF[0];
			case 0x04000216: return (ushort)(IF[0] >> 16);

			case 0x04000240: return (ushort)(GPU.VRAMCNT[0] | (GPU.VRAMCNT[1] << 8));
			case 0x04000242: return (ushort)(GPU.VRAMCNT[2] | (GPU.VRAMCNT[3] << 8));
			case 0x04000244: return (ushort)(GPU.VRAMCNT[4] | (GPU.VRAMCNT[5] << 8));
			case 0x04000246: return (ushort)(GPU.VRAMCNT[6] | (WRAMCnt << 8));
			case 0x04000248: return (ushort)(GPU.VRAMCNT[7] | (GPU.VRAMCNT[8] << 8));

			case 0x04000280: return DivCnt;
			case 0x04000290: return (ushort)DivNumerator[0];
			case 0x04000292: return (ushort)(DivNumerator[0] >> 16);
			case 0x04000294: return (ushort)DivNumerator[1];
			case 0x04000296: return (ushort)(DivNumerator[1] >> 16);
			case 0x04000298: return (ushort)DivDenominator[0];
			case 0x0400029A: return (ushort)(DivDenominator[0] >> 16);
			case 0x0400029C: return (ushort)DivDenominator[1];
			case 0x0400029E: return (ushort)(DivDenominator[1] >> 16);
			case 0x040002A0: return (ushort)DivQuotient[0];
			case 0x040002A2: return (ushort)(DivQuotient[0] >> 16);
			case 0x040002A4: return (ushort)DivQuotient[1];
			case 0x040002A6: return (ushort)(DivQuotient[1] >> 16);
			case 0x040002A8: return (ushort)DivRemainder[0];
			case 0x040002AA: return (ushort)(DivRemainder[0] >> 16);
			case 0x040002AC: return (ushort)DivRemainder[1];
			case 0x040002AE: return (ushort)(DivRemainder[1] >> 16);
			case 0x040002B0: return SqrtCnt;
			case 0x040002B4: return (ushort)SqrtRes;
			case 0x040002B6: return (ushort)(SqrtRes >> 16);
			case 0x040002B8: return (ushort)SqrtVal[0];
			case 0x040002BA: return (ushort)(SqrtVal[0] >> 16);
			case 0x040002BC: return (ushort)SqrtVal[1];
			case 0x040002BE: return (ushort)(SqrtVal[1] >> 16);

			case 0x04000300: return PostFlag9;
			case 0x04000304: return PowerControl9;
		}

		if ( IsGPU2DA( addr ) ) return GPU.GPU2D_A.Read16( addr );
		if ( IsGPU2DB( addr ) ) return GPU.GPU2D_B.Read16( addr );
		if ( IsGPU3D( addr ) ) return GPU3D.Read16( addr );
		return 0;
	}

	public uint ARM9IORead32( uint addr )
	{
		switch ( addr )
		{
			case 0x04000004: return (uint)(GPU.DispStat[0] | (GPU.VCount << 16));

			case 0x04000060: return GPU3D.Read32( addr );
			case 0x04000064 or 0x0400006C or 0x0400106C: return GPU.Read32( addr );

			case 0x040000B0: return DMAs[0].SrcAddr;
			case 0x040000B4: return DMAs[0].DstAddr;
			case 0x040000B8: return DMAs[0].Cnt;
			case 0x040000BC: return DMAs[1].SrcAddr;
			case 0x040000C0: return DMAs[1].DstAddr;
			case 0x040000C4: return DMAs[1].Cnt;
			case 0x040000C8: return DMAs[2].SrcAddr;
			case 0x040000CC: return DMAs[2].DstAddr;
			case 0x040000D0: return DMAs[2].Cnt;
			case 0x040000D4: return DMAs[3].SrcAddr;
			case 0x040000D8: return DMAs[3].DstAddr;
			case 0x040000DC: return DMAs[3].Cnt;

			case 0x040000E0: return DMA9Fill[0];
			case 0x040000E4: return DMA9Fill[1];
			case 0x040000E8: return DMA9Fill[2];
			case 0x040000EC: return DMA9Fill[3];

			case 0x04000100: return (uint)(TimerGetCounter( 0 ) | (Timers[0].Cnt << 16));
			case 0x04000104: return (uint)(TimerGetCounter( 1 ) | (Timers[1].Cnt << 16));
			case 0x04000108: return (uint)(TimerGetCounter( 2 ) | (Timers[2].Cnt << 16));
			case 0x0400010C: return (uint)(TimerGetCounter( 3 ) | (Timers[3].Cnt << 16));

			case 0x04000130: return (KeyInput & 0xFFFF) | ((uint)KeyCnt[0] << 16);

			case 0x04000180: return IPCSync9;
			case 0x04000184: return ARM9IORead16( addr );

			case 0x040001A0: return (uint)(CartSlot.Interfaces[0].SPICnt | (CartSlot.Interfaces[0].ReadSPIData() << 16));
			case 0x040001A4: return CartSlot.Interfaces[0].ROMCnt;

			case 0x04000208: return IME[0];
			case 0x04000210: return IE[0];
			case 0x04000214: return IF[0];

			case 0x04000240: return (uint)(GPU.VRAMCNT[0] | (GPU.VRAMCNT[1] << 8) | (GPU.VRAMCNT[2] << 16) | (GPU.VRAMCNT[3] << 24));
			case 0x04000244: return (uint)(GPU.VRAMCNT[4] | (GPU.VRAMCNT[5] << 8) | (GPU.VRAMCNT[6] << 16) | (WRAMCnt << 24));
			case 0x04000248: return (uint)(GPU.VRAMCNT[7] | (GPU.VRAMCNT[8] << 8));

			case 0x04000280: return DivCnt;
			case 0x04000290: return DivNumerator[0];
			case 0x04000294: return DivNumerator[1];
			case 0x04000298: return DivDenominator[0];
			case 0x0400029C: return DivDenominator[1];
			case 0x040002A0: return DivQuotient[0];
			case 0x040002A4: return DivQuotient[1];
			case 0x040002A8: return DivRemainder[0];
			case 0x040002AC: return DivRemainder[1];
			case 0x040002B0: return SqrtCnt;
			case 0x040002B4: return SqrtRes;
			case 0x040002B8: return SqrtVal[0];
			case 0x040002BC: return SqrtVal[1];

			case 0x04000300: return PostFlag9;
			case 0x04000304: return PowerControl9;

			case 0x04100000: return IPCFIFOReceive( 0 );
			case 0x04100010: return CartSlot.Interfaces[0].ReadROMData();
		}

		if ( IsGPU2DA( addr ) ) return GPU.GPU2D_A.Read32( addr );
		if ( IsGPU2DB( addr ) ) return GPU.GPU2D_B.Read32( addr );
		if ( IsGPU3D( addr ) ) return GPU3D.Read32( addr );
		return 0;
	}

	public void ARM9IOWrite8( uint addr, byte val )
	{
		switch ( addr )
		{
			case 0x04000004: GPU.SetDispStat( 0, val, 0x00FF ); return;
			case 0x04000005: GPU.SetDispStat( 0, (ushort)(val << 8), 0xFF00 ); return;
			case 0x04000006: GPU.SetVCount( val, 0x00FF ); return;
			case 0x04000007: GPU.SetVCount( (ushort)(val << 8), 0xFF00 ); return;

			case 0x04000060 or 0x04000061: GPU3D.Write8( addr, val ); return;
			case >= 0x04000064 and <= 0x0400006D:
			case 0x0400106C or 0x0400106D:
				GPU.Write8( addr, val );
				return;

			case 0x04000132: KeyCnt[0] = (ushort)((KeyCnt[0] & 0xFF00) | val); return;
			case 0x04000133: KeyCnt[0] = (ushort)((KeyCnt[0] & 0x00FF) | (val << 8)); return;

			case 0x04000181: WriteIPCSync9( (ushort)(val << 8) ); return;
			case 0x04000188: IPCFIFOSend( 0, val * 0x01010101u ); return;

			case 0x040001A0: CartSlot.Interfaces[0].WriteSPICnt( val, 0x00FF ); return;
			case 0x040001A1: CartSlot.Interfaces[0].WriteSPICnt( (ushort)(val << 8), 0xFF00 ); return;
			case 0x040001A2: CartSlot.Interfaces[0].WriteSPIData( val ); return;
			case 0x040001A4: CartSlot.Interfaces[0].WriteROMCnt( val, 0x000000FF ); return;
			case 0x040001A5: CartSlot.Interfaces[0].WriteROMCnt( (uint)val << 8, 0x0000FF00 ); return;
			case 0x040001A6: CartSlot.Interfaces[0].WriteROMCnt( (uint)val << 16, 0x00FF0000 ); return;
			case 0x040001A7: CartSlot.Interfaces[0].WriteROMCnt( (uint)val << 24, 0xFF000000 ); return;
			case >= 0x040001A8 and <= 0x040001AF: CartSlot.Interfaces[0].WriteROMCommand( addr - 0x040001A8, val ); return;

			case 0x04000208: IME[0] = val & 0x1u; UpdateIRQ( 0 ); return;

			case 0x04000240: GPU.MapVRAM_AB( 0, val ); return;
			case 0x04000241: GPU.MapVRAM_AB( 1, val ); return;
			case 0x04000242: GPU.MapVRAM_CD( 2, val ); return;
			case 0x04000243: GPU.MapVRAM_CD( 3, val ); return;
			case 0x04000244: GPU.MapVRAM_E( 4, val ); return;
			case 0x04000245: GPU.MapVRAM_FG( 5, val ); return;
			case 0x04000246: GPU.MapVRAM_FG( 6, val ); return;
			case 0x04000247: MapSharedWRAM( val ); return;
			case 0x04000248: GPU.MapVRAM_H( 7, val ); return;
			case 0x04000249: GPU.MapVRAM_I( 8, val ); return;

			case 0x04000300: PostFlag9 = (byte)((val | (PostFlag9 & 0x01)) & 0x03); return;
		}

		if ( IsGPU2DA( addr ) ) GPU.GPU2D_A.Write8( addr, val );
		else if ( IsGPU2DB( addr ) ) GPU.GPU2D_B.Write8( addr, val );
		else if ( IsGPU3D( addr ) ) GPU3D.Write8( addr, val );
	}

	public void ARM9IOWrite16( uint addr, ushort val )
	{
		switch ( addr )
		{
			case 0x04000004: GPU.SetDispStat( 0, val, 0xFFFF ); return;
			case 0x04000006: GPU.SetVCount( val, 0xFFFF ); return;

			case 0x04000060: GPU3D.Write16( addr, val ); return;
			case 0x04000064 or 0x04000066 or 0x04000068 or 0x0400006A or 0x0400006C or 0x0400106C: GPU.Write16( addr, val ); return;

			case 0x040000B8: DMAs[0].WriteCnt( (DMAs[0].Cnt & 0xFFFF0000) | val ); return;
			case 0x040000BA: DMAs[0].WriteCnt( (DMAs[0].Cnt & 0x0000FFFF) | ((uint)val << 16) ); return;
			case 0x040000C4: DMAs[1].WriteCnt( (DMAs[1].Cnt & 0xFFFF0000) | val ); return;
			case 0x040000C6: DMAs[1].WriteCnt( (DMAs[1].Cnt & 0x0000FFFF) | ((uint)val << 16) ); return;
			case 0x040000D0: DMAs[2].WriteCnt( (DMAs[2].Cnt & 0xFFFF0000) | val ); return;
			case 0x040000D2: DMAs[2].WriteCnt( (DMAs[2].Cnt & 0x0000FFFF) | ((uint)val << 16) ); return;
			case 0x040000DC: DMAs[3].WriteCnt( (DMAs[3].Cnt & 0xFFFF0000) | val ); return;
			case 0x040000DE: DMAs[3].WriteCnt( (DMAs[3].Cnt & 0x0000FFFF) | ((uint)val << 16) ); return;

			case 0x040000E0: DMA9Fill[0] = (DMA9Fill[0] & 0xFFFF0000) | val; return;
			case 0x040000E2: DMA9Fill[0] = (DMA9Fill[0] & 0x0000FFFF) | ((uint)val << 16); return;
			case 0x040000E4: DMA9Fill[1] = (DMA9Fill[1] & 0xFFFF0000) | val; return;
			case 0x040000E6: DMA9Fill[1] = (DMA9Fill[1] & 0x0000FFFF) | ((uint)val << 16); return;
			case 0x040000E8: DMA9Fill[2] = (DMA9Fill[2] & 0xFFFF0000) | val; return;
			case 0x040000EA: DMA9Fill[2] = (DMA9Fill[2] & 0x0000FFFF) | ((uint)val << 16); return;
			case 0x040000EC: DMA9Fill[3] = (DMA9Fill[3] & 0xFFFF0000) | val; return;
			case 0x040000EE: DMA9Fill[3] = (DMA9Fill[3] & 0x0000FFFF) | ((uint)val << 16); return;

			case 0x04000100: Timers[0].Reload = val; return;
			case 0x04000102: TimerStart( 0, val ); return;
			case 0x04000104: Timers[1].Reload = val; return;
			case 0x04000106: TimerStart( 1, val ); return;
			case 0x04000108: Timers[2].Reload = val; return;
			case 0x0400010A: TimerStart( 2, val ); return;
			case 0x0400010C: Timers[3].Reload = val; return;
			case 0x0400010E: TimerStart( 3, val ); return;

			case 0x04000132: KeyCnt[0] = val; return;

			case 0x04000180: WriteIPCSync9( val ); return;
			case 0x04000184: WriteIPCFIFOCnt( 0, ref IPCFIFOCnt9, IPCFIFO9, IPCFIFO7, val ); return;
			case 0x04000188: IPCFIFOSend( 0, val * 0x00010001u ); return;

			case 0x040001A0: CartSlot.Interfaces[0].WriteSPICnt( val, 0xFFFF ); return;
			case 0x040001A2: CartSlot.Interfaces[0].WriteSPIData( (byte)val ); return;
			case 0x040001A4: CartSlot.Interfaces[0].WriteROMCnt( val, 0x0000FFFF ); return;
			case 0x040001A6: CartSlot.Interfaces[0].WriteROMCnt( (uint)val << 16, 0xFFFF0000 ); return;
			case 0x040001A8 or 0x040001AA or 0x040001AC or 0x040001AE:
				CartSlot.Interfaces[0].WriteROMCommand( addr - 0x040001A8, (byte)val );
				CartSlot.Interfaces[0].WriteROMCommand( addr - 0x040001A8 + 1, (byte)(val >> 8) );
				return;
			case 0x040001B8: CartSlot.Interfaces[0].WriteKey2Seed0( (ulong)val << 32, 0x7F00000000 ); return;
			case 0x040001BA: CartSlot.Interfaces[0].WriteKey2Seed1( (ulong)val << 32, 0x7F00000000 ); return;

			case 0x04000204: SetExMemCnt( 0, val, 0xFFFF ); return;
			case 0x04000208: IME[0] = val & 0x1u; UpdateIRQ( 0 ); return;
			case 0x04000210: IE[0] = (IE[0] & 0xFFFF0000) | val; UpdateIRQ( 0 ); return;
			case 0x04000212: IE[0] = (IE[0] & 0x0000FFFF) | ((uint)val << 16); UpdateIRQ( 0 ); return;
			case 0x04000214: IF[0] &= ~(uint)val; GPU3D.CheckFIFOIRQ(); UpdateIRQ( 0 ); return;
			case 0x04000216: IF[0] &= ~((uint)val << 16); GPU3D.CheckFIFOIRQ(); UpdateIRQ( 0 ); return;

			case 0x04000240:
				GPU.MapVRAM_AB( 0, (byte)val );
				GPU.MapVRAM_AB( 1, (byte)(val >> 8) );
				return;
			case 0x04000242:
				GPU.MapVRAM_CD( 2, (byte)val );
				GPU.MapVRAM_CD( 3, (byte)(val >> 8) );
				return;
			case 0x04000244:
				GPU.MapVRAM_E( 4, (byte)val );
				GPU.MapVRAM_FG( 5, (byte)(val >> 8) );
				return;
			case 0x04000246:
				GPU.MapVRAM_FG( 6, (byte)val );
				MapSharedWRAM( (byte)(val >> 8) );
				return;
			case 0x04000248:
				GPU.MapVRAM_H( 7, (byte)val );
				GPU.MapVRAM_I( 8, (byte)(val >> 8) );
				return;

			case 0x04000280: DivCnt = val; StartDiv(); return;
			case 0x040002B0: SqrtCnt = val; StartSqrt(); return;

			case 0x04000300: PostFlag9 = (byte)((val | (PostFlag9 & 0x01)) & 0x03); return;
			case 0x04000304: SetPowerControl9( val ); return;
		}

		if ( IsGPU2DA( addr ) ) GPU.GPU2D_A.Write16( addr, val );
		else if ( IsGPU2DB( addr ) ) GPU.GPU2D_B.Write16( addr, val );
		else if ( IsGPU3D( addr ) ) GPU3D.Write16( addr, val );
	}

	public void ARM9IOWrite32( uint addr, uint val )
	{
		switch ( addr )
		{
			case 0x04000004:
				GPU.SetDispStat( 0, (ushort)val, 0xFFFF );
				GPU.SetVCount( (ushort)(val >> 16), 0xFFFF );
				return;

			case 0x04000060: GPU3D.Write32( addr, val ); return;
			case 0x04000064 or 0x04000068 or 0x0400006C or 0x0400106C: GPU.Write32( addr, val ); return;

			case 0x040000B0: DMAs[0].SrcAddr = val; return;
			case 0x040000B4: DMAs[0].DstAddr = val; return;
			case 0x040000B8: DMAs[0].WriteCnt( val ); return;
			case 0x040000BC: DMAs[1].SrcAddr = val; return;
			case 0x040000C0: DMAs[1].DstAddr = val; return;
			case 0x040000C4: DMAs[1].WriteCnt( val ); return;
			case 0x040000C8: DMAs[2].SrcAddr = val; return;
			case 0x040000CC: DMAs[2].DstAddr = val; return;
			case 0x040000D0: DMAs[2].WriteCnt( val ); return;
			case 0x040000D4: DMAs[3].SrcAddr = val; return;
			case 0x040000D8: DMAs[3].DstAddr = val; return;
			case 0x040000DC: DMAs[3].WriteCnt( val ); return;

			case 0x040000E0: DMA9Fill[0] = val; return;
			case 0x040000E4: DMA9Fill[1] = val; return;
			case 0x040000E8: DMA9Fill[2] = val; return;
			case 0x040000EC: DMA9Fill[3] = val; return;

			case 0x04000100:
				Timers[0].Reload = (ushort)val;
				TimerStart( 0, (ushort)(val >> 16) );
				return;
			case 0x04000104:
				Timers[1].Reload = (ushort)val;
				TimerStart( 1, (ushort)(val >> 16) );
				return;
			case 0x04000108:
				Timers[2].Reload = (ushort)val;
				TimerStart( 2, (ushort)(val >> 16) );
				return;
			case 0x0400010C:
				Timers[3].Reload = (ushort)val;
				TimerStart( 3, (ushort)(val >> 16) );
				return;

			case 0x04000130: KeyCnt[0] = (ushort)(val >> 16); return;

			case 0x04000180 or 0x04000184: ARM9IOWrite16( addr, (ushort)val ); return;
			case 0x04000188: IPCFIFOSend( 0, val ); return;

			case 0x040001A0:
				CartSlot.Interfaces[0].WriteSPICnt( (ushort)val, 0xFFFF );
				CartSlot.Interfaces[0].WriteSPIData( (byte)(val >> 16) );
				return;
			case 0x040001A4: CartSlot.Interfaces[0].WriteROMCnt( val, 0xFFFFFFFF ); return;
			case 0x040001A8 or 0x040001AC:
				CartSlot.Interfaces[0].WriteROMCommand( addr - 0x040001A8, (byte)val );
				CartSlot.Interfaces[0].WriteROMCommand( addr - 0x040001A8 + 1, (byte)(val >> 8) );
				CartSlot.Interfaces[0].WriteROMCommand( addr - 0x040001A8 + 2, (byte)(val >> 16) );
				CartSlot.Interfaces[0].WriteROMCommand( addr - 0x040001A8 + 3, (byte)(val >> 24) );
				return;
			case 0x040001B0: CartSlot.Interfaces[0].WriteKey2Seed0( val, 0x00FFFFFFFF ); return;
			case 0x040001B4: CartSlot.Interfaces[0].WriteKey2Seed1( val, 0x00FFFFFFFF ); return;

			case 0x04000208: IME[0] = val & 0x1; UpdateIRQ( 0 ); return;
			case 0x04000210: IE[0] = val; UpdateIRQ( 0 ); return;
			case 0x04000214: IF[0] &= ~val; GPU3D.CheckFIFOIRQ(); UpdateIRQ( 0 ); return;

			case 0x04000240:
				GPU.MapVRAM_AB( 0, (byte)val );
				GPU.MapVRAM_AB( 1, (byte)(val >> 8) );
				GPU.MapVRAM_CD( 2, (byte)(val >> 16) );
				GPU.MapVRAM_CD( 3, (byte)(val >> 24) );
				return;
			case 0x04000244:
				GPU.MapVRAM_E( 4, (byte)val );
				GPU.MapVRAM_FG( 5, (byte)(val >> 8) );
				GPU.MapVRAM_FG( 6, (byte)(val >> 16) );
				MapSharedWRAM( (byte)(val >> 24) );
				return;
			case 0x04000248:
				GPU.MapVRAM_H( 7, (byte)val );
				GPU.MapVRAM_I( 8, (byte)(val >> 8) );
				return;

			case 0x04000280: DivCnt = (ushort)val; StartDiv(); return;
			case 0x04000290: DivNumerator[0] = val; StartDiv(); return;
			case 0x04000294: DivNumerator[1] = val; StartDiv(); return;
			case 0x04000298: DivDenominator[0] = val; StartDiv(); return;
			case 0x0400029C: DivDenominator[1] = val; StartDiv(); return;

			case 0x040002B0: SqrtCnt = (ushort)val; StartSqrt(); return;
			case 0x040002B8: SqrtVal[0] = val; StartSqrt(); return;
			case 0x040002BC: SqrtVal[1] = val; StartSqrt(); return;

			case 0x04000304: SetPowerControl9( (ushort)val ); return;

			case 0x04100010: CartSlot.Interfaces[0].WriteROMData( val, 0xFFFFFFFF ); return;
		}

		if ( IsGPU2DA( addr ) ) GPU.GPU2D_A.Write32( addr, val );
		else if ( IsGPU2DB( addr ) ) GPU.GPU2D_B.Write32( addr, val );
		else if ( IsGPU3D( addr ) ) GPU3D.Write32( addr, val );
	}

	public byte ARM7IORead8( uint addr )
	{
		switch ( addr )
		{
			case 0x04000004: return (byte)GPU.DispStat[1];
			case 0x04000005: return (byte)(GPU.DispStat[1] >> 8);
			case 0x04000006: return (byte)GPU.VCount;
			case 0x04000007: return (byte)(GPU.VCount >> 8);

			case 0x04000130: return (byte)KeyInput;
			case 0x04000131: return (byte)(KeyInput >> 8);
			case 0x04000132: return (byte)KeyCnt[1];
			case 0x04000133: return (byte)(KeyCnt[1] >> 8);
			case 0x04000134: return (byte)RCnt;
			case 0x04000135: return (byte)(RCnt >> 8);
			case 0x04000136: return (byte)(KeyInput >> 16);
			case 0x04000137: return (byte)(KeyInput >> 24);

			case 0x04000138: return (byte)RtcRead();

			case 0x04000180: return (byte)IPCSync7;
			case 0x04000181: return (byte)(IPCSync7 >> 8);

			case 0x040001A0: return (byte)CartSlot.Interfaces[1].SPICnt;
			case 0x040001A1: return (byte)(CartSlot.Interfaces[1].SPICnt >> 8);
			case 0x040001A2: return CartSlot.Interfaces[1].ReadSPIData();
			case 0x040001A4: return (byte)CartSlot.Interfaces[1].ROMCnt;
			case 0x040001A5: return (byte)(CartSlot.Interfaces[1].ROMCnt >> 8);
			case 0x040001A6: return (byte)(CartSlot.Interfaces[1].ROMCnt >> 16);
			case 0x040001A7: return (byte)(CartSlot.Interfaces[1].ROMCnt >> 24);

			case 0x040001C2: return ReadSpiData();

			case 0x04000208: return (byte)IME[1];

			case 0x04000240: return GPU.VRAMSTAT;
			case 0x04000241: return WRAMCnt;

			case 0x04000300: return PostFlag7;
			case 0x04000304: return (byte)PowerControl7;
		}

		return IsSPU( addr ) ? SPU.Read8( addr ) : (byte)0;
	}

	public ushort ARM7IORead16( uint addr )
	{
		switch ( addr )
		{
			case 0x04000004: return GPU.DispStat[1];
			case 0x04000006: return GPU.VCount;

			case 0x040000B8: return (ushort)DMAs[4].Cnt;
			case 0x040000BA: return (ushort)(DMAs[4].Cnt >> 16);
			case 0x040000C4: return (ushort)DMAs[5].Cnt;
			case 0x040000C6: return (ushort)(DMAs[5].Cnt >> 16);
			case 0x040000D0: return (ushort)DMAs[6].Cnt;
			case 0x040000D2: return (ushort)(DMAs[6].Cnt >> 16);
			case 0x040000DC: return (ushort)DMAs[7].Cnt;
			case 0x040000DE: return (ushort)(DMAs[7].Cnt >> 16);

			case 0x04000100: return TimerGetCounter( 4 );
			case 0x04000102: return Timers[4].Cnt;
			case 0x04000104: return TimerGetCounter( 5 );
			case 0x04000106: return Timers[5].Cnt;
			case 0x04000108: return TimerGetCounter( 6 );
			case 0x0400010A: return Timers[6].Cnt;
			case 0x0400010C: return TimerGetCounter( 7 );
			case 0x0400010E: return Timers[7].Cnt;

			case 0x04000130: return (ushort)KeyInput;
			case 0x04000132: return KeyCnt[1];
			case 0x04000134: return RCnt;
			case 0x04000136: return (ushort)(KeyInput >> 16);

			case 0x04000138: return RtcRead();

			case 0x04000180: return IPCSync7;
			case 0x04000184: return IPCFIFOStatus( IPCFIFOCnt7, IPCFIFO7, IPCFIFO9 );

			case 0x040001A0: return CartSlot.Interfaces[1].SPICnt;
			case 0x040001A2: return CartSlot.Interfaces[1].ReadSPIData();
			case 0x040001A4: return (ushort)CartSlot.Interfaces[1].ROMCnt;
			case 0x040001A6: return (ushort)(CartSlot.Interfaces[1].ROMCnt >> 16);

			case 0x040001C0: return SpiCnt;
			case 0x040001C2: return ReadSpiData();

			case 0x04000204: return ExMemCnt[1];
			case 0x04000206: return WifiPowered ? WifiWaitCnt : (ushort)0;

			case 0x04000208: return (ushort)IME[1];
			case 0x04000210: return (ushort)IE[1];
			case 0x04000212: return (ushort)(IE[1] >> 16);

			case 0x04000300: return PostFlag7;
			case 0x04000304: return PowerControl7;
			case 0x04000308: return (ushort)ARM7BIOSProt;
		}

		return IsSPU( addr ) ? SPU.Read16( addr ) : (ushort)0;
	}

	public uint ARM7IORead32( uint addr )
	{
		switch ( addr )
		{
			case 0x04000004: return (uint)(GPU.DispStat[1] | (GPU.VCount << 16));

			case 0x040000B0: return DMAs[4].SrcAddr;
			case 0x040000B4: return DMAs[4].DstAddr;
			case 0x040000B8: return DMAs[4].Cnt;
			case 0x040000BC: return DMAs[5].SrcAddr;
			case 0x040000C0: return DMAs[5].DstAddr;
			case 0x040000C4: return DMAs[5].Cnt;
			case 0x040000C8: return DMAs[6].SrcAddr;
			case 0x040000CC: return DMAs[6].DstAddr;
			case 0x040000D0: return DMAs[6].Cnt;
			case 0x040000D4: return DMAs[7].SrcAddr;
			case 0x040000D8: return DMAs[7].DstAddr;
			case 0x040000DC: return DMAs[7].Cnt;

			case 0x04000100: return (uint)(TimerGetCounter( 4 ) | (Timers[4].Cnt << 16));
			case 0x04000104: return (uint)(TimerGetCounter( 5 ) | (Timers[5].Cnt << 16));
			case 0x04000108: return (uint)(TimerGetCounter( 6 ) | (Timers[6].Cnt << 16));
			case 0x0400010C: return (uint)(TimerGetCounter( 7 ) | (Timers[7].Cnt << 16));

			case 0x04000130: return (KeyInput & 0xFFFF) | ((uint)KeyCnt[1] << 16);
			case 0x04000134: return RCnt | (KeyInput & 0xFFFF0000);
			case 0x04000138: return RtcRead();

			case 0x04000180: return IPCSync7;
			case 0x04000184: return ARM7IORead16( addr );

			case 0x040001A0: return (uint)(CartSlot.Interfaces[1].SPICnt | (CartSlot.Interfaces[1].ReadSPIData() << 16));
			case 0x040001A4: return CartSlot.Interfaces[1].ROMCnt;

			case 0x040001C0: return (uint)(SpiCnt | (ReadSpiData() << 16));

			case 0x04000208: return IME[1];
			case 0x04000210: return IE[1];
			case 0x04000214: return IF[1];

			case 0x04000304: return PowerControl7;
			case 0x04000308: return ARM7BIOSProt;

			case 0x04100000: return IPCFIFOReceive( 1 );
			case 0x04100010: return CartSlot.Interfaces[1].ReadROMData();
		}

		return IsSPU( addr ) ? SPU.Read32( addr ) : 0;
	}

	public void ARM7IOWrite8( uint addr, byte val )
	{
		switch ( addr )
		{
			case 0x04000004: GPU.SetDispStat( 1, val, 0x00FF ); return;
			case 0x04000005: GPU.SetDispStat( 1, (ushort)(val << 8), 0xFF00 ); return;
			case 0x04000006: GPU.SetVCount( val, 0x00FF ); return;
			case 0x04000007: GPU.SetVCount( (ushort)(val << 8), 0xFF00 ); return;

			case 0x04000132: KeyCnt[1] = (ushort)((KeyCnt[1] & 0xFF00) | val); return;
			case 0x04000133: KeyCnt[1] = (ushort)((KeyCnt[1] & 0x00FF) | (val << 8)); return;
			case 0x04000134: RCnt = (ushort)((RCnt & 0xFF00) | val); return;
			case 0x04000135: RCnt = (ushort)((RCnt & 0x00FF) | (val << 8)); return;

			case 0x04000138: RtcWrite( val, true ); return;

			case 0x04000181: WriteIPCSync7( (ushort)(val << 8) ); return;
			case 0x04000188: IPCFIFOSend( 1, val * 0x01010101u ); return;

			case 0x040001A0: CartSlot.Interfaces[1].WriteSPICnt( val, 0x00FF ); return;
			case 0x040001A1: CartSlot.Interfaces[1].WriteSPICnt( (ushort)(val << 8), 0xFF00 ); return;
			case 0x040001A2: CartSlot.Interfaces[1].WriteSPIData( val ); return;
			case 0x040001A4: CartSlot.Interfaces[1].WriteROMCnt( val, 0x000000FF ); return;
			case 0x040001A5: CartSlot.Interfaces[1].WriteROMCnt( (uint)val << 8, 0x0000FF00 ); return;
			case 0x040001A6: CartSlot.Interfaces[1].WriteROMCnt( (uint)val << 16, 0x00FF0000 ); return;
			case 0x040001A7: CartSlot.Interfaces[1].WriteROMCnt( (uint)val << 24, 0xFF000000 ); return;
			case >= 0x040001A8 and <= 0x040001AF: CartSlot.Interfaces[1].WriteROMCommand( addr - 0x040001A8, val ); return;

			case 0x040001C2: WriteSpiData( val ); return;

			case 0x04000208: IME[1] = val & 0x1u; UpdateIRQ( 1 ); return;

			case 0x04000300: WritePostFlag7( val ); return;

			case 0x04000301:
				switch ( val & 0xC0 )
				{
					case 0x40: Stop( "GBAModeNotSupported" ); return;
					case 0x80: ARM7.Halt( 1 ); return;
					case 0xC0: EnterSleepMode(); return;
				}
				return;
		}

		if ( IsSPU( addr ) ) SPU.Write8( addr, val );
	}

	public void ARM7IOWrite16( uint addr, ushort val )
	{
		switch ( addr )
		{
			case 0x04000004: GPU.SetDispStat( 1, val, 0xFFFF ); return;
			case 0x04000006: GPU.SetVCount( val, 0xFFFF ); return;

			case 0x040000B8: DMAs[4].WriteCnt( (DMAs[4].Cnt & 0xFFFF0000) | val ); return;
			case 0x040000BA: DMAs[4].WriteCnt( (DMAs[4].Cnt & 0x0000FFFF) | ((uint)val << 16) ); return;
			case 0x040000C4: DMAs[5].WriteCnt( (DMAs[5].Cnt & 0xFFFF0000) | val ); return;
			case 0x040000C6: DMAs[5].WriteCnt( (DMAs[5].Cnt & 0x0000FFFF) | ((uint)val << 16) ); return;
			case 0x040000D0: DMAs[6].WriteCnt( (DMAs[6].Cnt & 0xFFFF0000) | val ); return;
			case 0x040000D2: DMAs[6].WriteCnt( (DMAs[6].Cnt & 0x0000FFFF) | ((uint)val << 16) ); return;
			case 0x040000DC: DMAs[7].WriteCnt( (DMAs[7].Cnt & 0xFFFF0000) | val ); return;
			case 0x040000DE: DMAs[7].WriteCnt( (DMAs[7].Cnt & 0x0000FFFF) | ((uint)val << 16) ); return;

			case 0x04000100: Timers[4].Reload = val; return;
			case 0x04000102: TimerStart( 4, val ); return;
			case 0x04000104: Timers[5].Reload = val; return;
			case 0x04000106: TimerStart( 5, val ); return;
			case 0x04000108: Timers[6].Reload = val; return;
			case 0x0400010A: TimerStart( 6, val ); return;
			case 0x0400010C: Timers[7].Reload = val; return;
			case 0x0400010E: TimerStart( 7, val ); return;

			case 0x04000132: KeyCnt[1] = val; return;
			case 0x04000134: RCnt = val; return;

			case 0x04000138: RtcWrite( val, false ); return;

			case 0x04000180: WriteIPCSync7( val ); return;
			case 0x04000184: WriteIPCFIFOCnt( 1, ref IPCFIFOCnt7, IPCFIFO7, IPCFIFO9, val ); return;
			case 0x04000188: IPCFIFOSend( 1, val * 0x00010001u ); return;

			case 0x040001A0: CartSlot.Interfaces[1].WriteSPICnt( val, 0xFFFF ); return;
			case 0x040001A2: CartSlot.Interfaces[1].WriteSPIData( (byte)val ); return;
			case 0x040001A4: CartSlot.Interfaces[1].WriteROMCnt( val, 0x0000FFFF ); return;
			case 0x040001A6: CartSlot.Interfaces[1].WriteROMCnt( (uint)val << 16, 0xFFFF0000 ); return;
			case 0x040001A8 or 0x040001AA or 0x040001AC or 0x040001AE:
				CartSlot.Interfaces[1].WriteROMCommand( addr - 0x040001A8, (byte)val );
				CartSlot.Interfaces[1].WriteROMCommand( addr - 0x040001A8 + 1, (byte)(val >> 8) );
				return;
			case 0x040001B8: CartSlot.Interfaces[1].WriteKey2Seed0( (ulong)val << 32, 0x7F00000000 ); return;
			case 0x040001BA: CartSlot.Interfaces[1].WriteKey2Seed1( (ulong)val << 32, 0x7F00000000 ); return;

			case 0x040001C0: WriteSpiCnt( val ); return;
			case 0x040001C2: WriteSpiData( (byte)val ); return;

			case 0x04000204: SetExMemCnt( 1, val, 0xFFFF ); return;
			case 0x04000206: if ( WifiPowered ) SetWifiWaitCnt( val ); return;

			case 0x04000208: IME[1] = val & 0x1u; UpdateIRQ( 1 ); return;
			case 0x04000210: IE[1] = (IE[1] & 0xFFFF0000) | val; UpdateIRQ( 1 ); return;
			case 0x04000212: IE[1] = (IE[1] & 0x0000FFFF) | ((uint)val << 16); UpdateIRQ( 1 ); return;

			case 0x04000300: WritePostFlag7( val ); return;
			case 0x04000304: SetPowerControl7( val ); return;
			case 0x04000308: WriteARM7BIOSProt( val ); return;
		}

		if ( IsSPU( addr ) ) SPU.Write16( addr, val );
	}

	public void ARM7IOWrite32( uint addr, uint val )
	{
		switch ( addr )
		{
			case 0x04000004:
				GPU.SetDispStat( 1, (ushort)val, 0xFFFF );
				GPU.SetVCount( (ushort)(val >> 16), 0xFFFF );
				return;

			case 0x040000B0: DMAs[4].SrcAddr = val; return;
			case 0x040000B4: DMAs[4].DstAddr = val; return;
			case 0x040000B8: DMAs[4].WriteCnt( val ); return;
			case 0x040000BC: DMAs[5].SrcAddr = val; return;
			case 0x040000C0: DMAs[5].DstAddr = val; return;
			case 0x040000C4: DMAs[5].WriteCnt( val ); return;
			case 0x040000C8: DMAs[6].SrcAddr = val; return;
			case 0x040000CC: DMAs[6].DstAddr = val; return;
			case 0x040000D0: DMAs[6].WriteCnt( val ); return;
			case 0x040000D4: DMAs[7].SrcAddr = val; return;
			case 0x040000D8: DMAs[7].DstAddr = val; return;
			case 0x040000DC: DMAs[7].WriteCnt( val ); return;

			case 0x04000100:
				Timers[4].Reload = (ushort)val;
				TimerStart( 4, (ushort)(val >> 16) );
				return;
			case 0x04000104:
				Timers[5].Reload = (ushort)val;
				TimerStart( 5, (ushort)(val >> 16) );
				return;
			case 0x04000108:
				Timers[6].Reload = (ushort)val;
				TimerStart( 6, (ushort)(val >> 16) );
				return;
			case 0x0400010C:
				Timers[7].Reload = (ushort)val;
				TimerStart( 7, (ushort)(val >> 16) );
				return;

			case 0x04000130: KeyCnt[1] = (ushort)(val >> 16); return;
			case 0x04000134: RCnt = (ushort)val; return;
			case 0x04000138: RtcWrite( (ushort)val, false ); return;

			case 0x04000180 or 0x04000184: ARM7IOWrite16( addr, (ushort)val ); return;
			case 0x04000188: IPCFIFOSend( 1, val ); return;

			case 0x040001A0:
				CartSlot.Interfaces[1].WriteSPICnt( (ushort)val, 0xFFFF );
				CartSlot.Interfaces[1].WriteSPIData( (byte)(val >> 16) );
				return;
			case 0x040001A4: CartSlot.Interfaces[1].WriteROMCnt( val, 0xFFFFFFFF ); return;
			case 0x040001A8 or 0x040001AC:
				CartSlot.Interfaces[1].WriteROMCommand( addr - 0x040001A8, (byte)val );
				CartSlot.Interfaces[1].WriteROMCommand( addr - 0x040001A8 + 1, (byte)(val >> 8) );
				CartSlot.Interfaces[1].WriteROMCommand( addr - 0x040001A8 + 2, (byte)(val >> 16) );
				CartSlot.Interfaces[1].WriteROMCommand( addr - 0x040001A8 + 3, (byte)(val >> 24) );
				return;
			case 0x040001B0: CartSlot.Interfaces[1].WriteKey2Seed0( val, 0x00FFFFFFFF ); return;
			case 0x040001B4: CartSlot.Interfaces[1].WriteKey2Seed1( val, 0x00FFFFFFFF ); return;

			case 0x040001C0:
				WriteSpiCnt( (ushort)val );
				WriteSpiData( (byte)(val >> 16) );
				return;

			case 0x04000208: IME[1] = val & 0x1; UpdateIRQ( 1 ); return;
			case 0x04000210: IE[1] = val; UpdateIRQ( 1 ); return;
			case 0x04000214: IF[1] &= ~val; UpdateIRQ( 1 ); return;

			case 0x04000304: SetPowerControl7( (ushort)val ); return;
			case 0x04000308: WriteARM7BIOSProt( (ushort)val ); return;

			case 0x04100010: CartSlot.Interfaces[1].WriteROMData( val, 0xFFFFFFFF ); return;
		}

		if ( IsSPU( addr ) ) SPU.Write32( addr, val );
	}

	private void SetPowerControl9( ushort val )
	{
		PowerControl9 = (ushort)(val & 0x820F);
		GPU.SetPowerCnt( PowerControl9 );
	}

	private void SetPowerControl7( ushort val )
	{
		int change = PowerControl7 ^ val;
		PowerControl7 = (ushort)(val & 0x0003);
		SPU.SetPowerCnt( val & 0x0001u );
		Wifi.SetPowerCnt( val & 0x0002u );
		if ( (change & 0x0002) != 0 )
			UpdateWifiTimings();
	}

	private void WritePostFlag7( ushort val )
	{
		if ( ARM7.R[15] >= 0x4000 )
			return;

		if ( (PostFlag7 & 0x01) == 0 )
			PostFlag7 = (byte)(val & 0x01);
	}

	private void WriteARM7BIOSProt( ushort val )
	{
		if ( ARM7BIOSProt == 0 )
			ARM7BIOSProt = (uint)(val & 0xFFFE);
	}
}
