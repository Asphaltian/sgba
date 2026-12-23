namespace Emulotl.Nds;

public sealed partial class GPU
{
	public byte Read8( uint addr )
	{
		ushort ret = Read16( addr & ~0x1u );
		return (addr & 0x1) != 0 ? (byte)(ret >> 8) : (byte)ret;
	}

	public ushort Read16( uint addr )
	{
		switch ( addr )
		{
			case 0x04000064: return (ushort)CaptureCnt;
			case 0x04000066: return (ushort)(CaptureCnt >> 16);

			case 0x0400006C: return MasterBrightnessA;
			case 0x0400106C: return MasterBrightnessB;
		}

		return 0;
	}

	public uint Read32( uint addr )
	{
		switch ( addr )
		{
			case 0x04000064: return CaptureCnt;

			case 0x0400006C: return MasterBrightnessA;
			case 0x0400106C: return MasterBrightnessB;
		}

		return 0;
	}

	public void Write8( uint addr, byte val )
	{
		switch ( addr )
		{
			case 0x04000004: SetDispStat( 0, val, 0x00FF ); return;
			case 0x04000005: SetDispStat( 0, (ushort)(val << 8), 0xFF00 ); return;
			case 0x04000006: SetVCount( val, 0x00FF ); return;
			case 0x04000007: SetVCount( (ushort)(val << 8), 0xFF00 ); return;

			case 0x04000064: CaptureCnt = (CaptureCnt & 0xFFFFFF00) | (val & 0x1Fu); return;
			case 0x04000065: CaptureCnt = (CaptureCnt & 0xFFFF00FF) | ((val & 0x1Fu) << 8); return;
			case 0x04000066: CaptureCnt = (CaptureCnt & 0xFF00FFFF) | ((val & 0x3Fu) << 16); return;
			case 0x04000067: CaptureCnt = (CaptureCnt & 0x00FFFFFF) | ((val & 0xEFu) << 24); return;

			case 0x04000068: DispFIFO[DispFIFOWritePtr] = (ushort)(val * 0x0101); return;
			case 0x04000069: return;
			case 0x0400006A: DispFIFO[DispFIFOWritePtr + 1] = (ushort)(val * 0x0101); return;
			case 0x0400006B: AdvanceDisplayFIFO(); return;

			case 0x0400006C: MasterBrightnessA = (ushort)((MasterBrightnessA & 0xFF00) | (val & 0x1F)); return;
			case 0x0400006D: MasterBrightnessA = (ushort)((MasterBrightnessA & 0x00FF) | ((val & 0xC0) << 8)); return;
			case 0x0400106C: MasterBrightnessB = (ushort)((MasterBrightnessB & 0xFF00) | (val & 0x1F)); return;
			case 0x0400106D: MasterBrightnessB = (ushort)((MasterBrightnessB & 0x00FF) | ((val & 0xC0) << 8)); return;
		}
	}

	public void Write16( uint addr, ushort val )
	{
		switch ( addr )
		{
			case 0x04000004: SetDispStat( 0, val, 0xFFFF ); return;
			case 0x04000006: SetVCount( val, 0xFFFF ); return;

			case 0x04000064: CaptureCnt = (CaptureCnt & 0xFFFF0000) | (val & 0x1F1Fu); return;
			case 0x04000066: CaptureCnt = (CaptureCnt & 0xFFFF) | ((val & 0xEF3Fu) << 16); return;

			case 0x04000068: DispFIFO[DispFIFOWritePtr] = val; return;
			case 0x0400006A:
				DispFIFO[DispFIFOWritePtr + 1] = val;
				AdvanceDisplayFIFO();
				return;

			case 0x0400006C: MasterBrightnessA = (ushort)(val & 0xC01F); return;
			case 0x0400106C: MasterBrightnessB = (ushort)(val & 0xC01F); return;
		}
	}

	public void Write32( uint addr, uint val )
	{
		switch ( addr )
		{
			case 0x04000004:
				SetDispStat( 0, (ushort)val, 0xFFFF );
				SetVCount( (ushort)(val >> 16), 0xFFFF );
				return;

			case 0x04000064: CaptureCnt = val & 0xEF3F1F1F; return;

			case 0x04000068:
				DispFIFO[DispFIFOWritePtr] = (ushort)val;
				DispFIFO[DispFIFOWritePtr + 1] = (ushort)(val >> 16);
				AdvanceDisplayFIFO();
				return;

			case 0x0400006C: MasterBrightnessA = (ushort)(val & 0xC01F); return;
			case 0x0400106C: MasterBrightnessB = (ushort)(val & 0xC01F); return;
		}
	}

	private void AdvanceDisplayFIFO()
	{
		DispFIFOWritePtr += 2;
		DispFIFOWritePtr &= 0xF;
	}
}
