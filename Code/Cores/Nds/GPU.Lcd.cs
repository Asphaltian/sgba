namespace Emulotl.Nds;

public sealed partial class GPU
{
	private const int LineCycles = 355 * 6;
	private const int HBlankCycles = 48 + (256 * 6);

	private const uint LCD_StartHBlank = 0;
	private const uint LCD_StartScanline = 1;
	private const uint LCD_FinishFrame = 2;

	public ushort VCount;
	public ushort[] DispStat = new ushort[2];
	public ushort[] VMatch = new ushort[2];
	public ushort TotalScanlines;

	public bool ScreensEnabled;
	public bool ScreenSwap;

	private ushort NextVCount;
	private bool VCountOverride;

	private bool RunFIFO;
	private readonly ushort[] DispFIFO = new ushort[16];
	private uint DispFIFOReadPtr;
	private uint DispFIFOWritePtr;
	public readonly ushort[] DispFIFOBuffer = new ushort[256];

	public uint CaptureCnt;
	public bool CaptureEnable;

	private void ResetLcd()
	{
		VCount = 0;
		DispStat[0] = DispStat[1] = 0;
		VMatch[0] = VMatch[1] = 0;
		TotalScanlines = 0;
		ScreensEnabled = false;
		ScreenSwap = false;
		CaptureCnt = 0;
		CaptureEnable = false;
		NextVCount = 0;
		VCountOverride = false;

		RunFIFO = false;
		Array.Clear( DispFIFO );
		DispFIFOReadPtr = 0;
		DispFIFOWritePtr = 0;
		Array.Clear( DispFIFOBuffer );
	}

	public void LcdEvent( uint funcId, uint param )
	{
		switch ( funcId )
		{
			case LCD_StartHBlank: StartHBlank( param ); break;
			case LCD_StartScanline: StartScanline( param ); break;
			case LCD_FinishFrame: FinishFrame( param ); break;
		}
	}

	private void SetDispStatIRQ( int cpu, int num )
	{
		ushort irqmask = (ushort)(1 << num);
		ushort enablemask = (ushort)(1 << (num + 3));

		if ( (DispStat[cpu] & irqmask) != 0 )
			return;

		DispStat[cpu] |= irqmask;
		if ( (DispStat[cpu] & enablemask) != 0 )
			NDS.SetIRQ( (uint)cpu, num );
	}

	public void SetDispStat( int cpu, ushort val, ushort mask )
	{
		const ushort ro_mask = 0x0047;

		val &= (ushort)(mask & ~ro_mask);
		DispStat[cpu] &= (ushort)(~mask | ro_mask);
		DispStat[cpu] |= val;

		VMatch[cpu] = (ushort)((DispStat[cpu] >> 8) | ((DispStat[cpu] & 0x80) << 1));
	}

	public void SetVCount( ushort val, ushort mask )
	{
		val &= (ushort)(mask & 0x1FF);
		NextVCount = (ushort)((NextVCount & ~mask) | (val & mask));
		NDS.GPU3D.AbortFrame = true;
		VCountOverride = true;
	}

	private bool UsesDisplayFIFO()
	{
		if ( ((GPU2D_A.DispCnt >> 16) & 0x3) == 3 )
			return true;
		if ( (CaptureCnt & (1 << 25)) != 0 && ((CaptureCnt >> 29) & 0x3) != 0 )
			return true;

		return false;
	}

	private void SampleDisplayFIFO( uint offset, uint num )
	{
		for ( uint i = 0; i < num; i++ )
		{
			ushort val = DispFIFO[DispFIFOReadPtr];
			DispFIFOReadPtr++;
			DispFIFOReadPtr &= 0xF;

			DispFIFOBuffer[offset + i] = val;
		}
	}

	public void DisplayFIFO( uint x )
	{
		if ( x > 0 )
		{
			if ( x == 8 )
				SampleDisplayFIFO( 0, 5 );
			else
				SampleDisplayFIFO( x - 11, 8 );
		}

		if ( x < 256 )
		{
			NDS.CheckDMAs( 0, 0x04 );
			NDS.ScheduleEvent( SysEvent.DisplayFifo, true, 6 * 8, 0, x + 8 );
		}
		else
		{
			SampleDisplayFIFO( 253, 3 );
		}
	}

	public void StartFrame()
	{
		ScreensEnabled = (NDS.PowerControl9 & (1 << 0)) != 0;
		RunFIFO = UsesDisplayFIFO() || NDS.DMAsInMode( 0, 0x04 );

		TotalScanlines = 0;
		StartScanline( 0 );
	}

	private void StartScanline( uint line )
	{
		DispStat[0] &= unchecked((ushort)~(1 << 1));
		DispStat[1] &= unchecked((ushort)~(1 << 1));

		if ( line == 0 )
			VCount = 0;
		else
		{
			VCount++;
			VCount &= 0x1FF;
		}

		GPU2D_A.UpdateWindows( VCount );
		GPU2D_B.UpdateWindows( VCount );

		if ( VCount >= 2 && VCount < 194 )
			NDS.CheckDMAs( 0, 0x03 );
		else if ( VCount == 194 )
			NDS.StopDMAs( 0, 0x03 );

		if ( VCount < 192 && RunFIFO )
			NDS.ScheduleEvent( SysEvent.DisplayFifo, false, 32, 0, 0 );

		if ( VCount == 0 )
		{
			if ( (CaptureCnt & (1u << 31)) != 0 )
			{
				CaptureEnable = true;
				CheckCaptureStart();
			}
		}
		else if ( VCount == 192 )
		{
			SetDispStatIRQ( 0, 0 );
			SetDispStatIRQ( 1, 0 );

			if ( CaptureEnable )
				CheckCaptureEnd();

			DispFIFOReadPtr = 0;
			DispFIFOWritePtr = 0;

			DispStat[0] |= 1 << 0;
			DispStat[1] |= 1 << 0;

			NDS.StopDMAs( 0, 0x04 );

			NDS.CheckDMAs( 0, 0x01 );
			NDS.CheckDMAs( 1, 0x11 );

			NDS.GPU3D.VBlank();

			NDS.Renderer.VBlank();

			if ( CaptureEnable )
			{
				CaptureCnt &= ~(1u << 31);
				CaptureEnable = false;
			}
		}
		else if ( VCount == 262 )
		{
			DispStat[0] &= unchecked((ushort)~(1 << 0));
			DispStat[1] &= unchecked((ushort)~(1 << 0));
		}

		if ( VCountOverride )
		{
			VCount = NextVCount;
			VCountOverride = false;
		}

		if ( VCount == VMatch[0] ) SetDispStatIRQ( 0, 2 );
		else DispStat[0] &= unchecked((ushort)~(1 << 2));

		if ( VCount == VMatch[1] ) SetDispStatIRQ( 1, 2 );
		else DispStat[1] &= unchecked((ushort)~(1 << 2));

		NDS.ScheduleEvent( SysEvent.Lcd, true, HBlankCycles, LCD_StartHBlank, line );
	}

	private void StartHBlank( uint line )
	{
		DispStat[0] |= 1 << 1;
		DispStat[1] |= 1 << 1;

		bool resetregs = VCount == 262;

		GPU2D_A.UpdateRegistersPreDraw( resetregs );
		GPU2D_B.UpdateRegistersPreDraw( resetregs );

		if ( VCount < 192 )
		{
			if ( line < 192 )
				NDS.Renderer.DrawScanline( line );
			if ( line < 191 )
				NDS.Renderer.DrawSprites( line + 1 );

			NDS.CheckDMAs( 0, 0x02 );
		}
		else if ( VCount == 215 )
		{
			NDS.Renderer.Start3DRendering();
		}
		else if ( VCount == 262 )
		{
			NDS.Renderer.DrawSprites( 0 );
		}

		GPU2D_A.UpdateRegistersPostDraw( resetregs );
		GPU2D_B.UpdateRegistersPostDraw( resetregs );

		if ( (DispStat[0] & (1 << 4)) != 0 ) NDS.SetIRQ( 0, IRQ.HBlank );
		if ( (DispStat[1] & (1 << 4)) != 0 ) NDS.SetIRQ( 1, IRQ.HBlank );

		if ( VCount == 262 || VCount == 511 )
			NDS.ScheduleEvent( SysEvent.Lcd, true, LineCycles - HBlankCycles, LCD_FinishFrame, line + 1 );
		else
			NDS.ScheduleEvent( SysEvent.Lcd, true, LineCycles - HBlankCycles, LCD_StartScanline, line + 1 );
	}

	private void FinishFrame( uint lines )
	{
		NDS.Renderer.SwapBuffers();

		TotalScanlines = (ushort)lines;

		NDS.GPU3D.AbortFrame = false;
	}

	public void BlankFrame()
	{
		TotalScanlines = 263;
	}

	private void DoSavestateLcd( Savestate file )
	{
		file.Var( ref ScreensEnabled );
		file.Var( ref ScreenSwap );

		file.Var( ref VCount );
		file.Var( ref VCountOverride );
		file.Var( ref NextVCount );
		file.Var( ref TotalScanlines );

		file.VarArray( DispStat );
		file.VarArray( VMatch );

		file.Var( ref RunFIFO );
		file.VarArray( DispFIFO );
		file.Var( ref DispFIFOReadPtr );
		file.Var( ref DispFIFOWritePtr );
		file.VarArray( DispFIFOBuffer );
	}
}
