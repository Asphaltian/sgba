namespace Emulotl.Nds;

public sealed partial class ComputeRenderer
{
	private const int MaxQueuedFrames = 8;

	private readonly NDS NDS;
	private readonly GPU GPU;
	private readonly GPU3D GPU3D;
	private readonly ComputeRenderer2D Rend2D_A;
	private readonly ComputeRenderer2D Rend2D_B;
	private readonly ComputeRenderer3D Rend3D;

	private readonly ushort[][] AuxInputBuffer = [new ushort[256 * 256], new ushort[256 * 192]];
	private readonly bool[][] AuxInputDirty = [new bool[256], new bool[192]];
	private int AuxUsageMask;

	private uint DispCntA;
	private uint DispCntB;
	private ushort MasterBrightnessA;
	private ushort MasterBrightnessB;
	private uint CaptureCnt;

	private int LastLine;
	private int LastCapLine;
	private int Aux0VRAMCap = -1;

	private readonly int[] ScreenSwap = new int[ScreenHeight];
	private readonly int[] SrcAOffset = new int[ScreenHeight];

	private readonly object _queueLock = new();
	private readonly Queue<RenderCommandBuffer> _queued = new();
	private readonly Stack<RenderCommandBuffer> _free = new();

	public RenderCommandBuffer Commands { get; private set; } = new();
	public bool NeedPartialRender { get; private set; }

	public ComputeRenderer( NDS nds )
	{
		NDS = nds;
		GPU = nds.GPU;
		GPU3D = nds.GPU3D;
		Rend2D_A = new ComputeRenderer2D( GPU.GPU2D_A, GPU, GPU3D, this );
		Rend2D_B = new ComputeRenderer2D( GPU.GPU2D_B, GPU, GPU3D, this );
		Rend3D = new ComputeRenderer3D( GPU3D, GPU, this );
	}

	public void Reset()
	{
		Array.Clear( ScreenSwap );
		Array.Clear( SrcAOffset );

		AuxUsageMask = 0;

		DispCntA = 0;
		DispCntB = 0;
		MasterBrightnessA = 0;
		MasterBrightnessB = 0;
		CaptureCnt = 0;

		NeedPartialRender = false;
		LastLine = 0;
		LastCapLine = 0;
		Aux0VRAMCap = -1;

		Rend2D_A.Reset();
		Rend2D_B.Reset();
		Rend3D.Reset();
	}

	public void DrawScanline( uint line )
	{
		if ( !GpuReady )
			return;

		uint dispcntDiffA = DispCntA ^ GPU.GPU2D_A.DispCnt;
		uint dispcntDiffB = DispCntB ^ GPU.GPU2D_B.DispCnt;
		uint capturecntDiff = CaptureCnt ^ GPU.CaptureCnt;

		bool needRender = (dispcntDiffA & 0xF0000) != 0
			|| (dispcntDiffB & 0x10000) != 0
			|| MasterBrightnessA != GPU.MasterBrightnessA
			|| MasterBrightnessB != GPU.MasterBrightnessB;
		bool needCapture = false;

		if ( GPU.CaptureEnable && (capturecntDiff & 0x7FFFFFFF) != 0 )
		{
			needRender = true;
			needCapture = true;
		}

		NeedPartialRender = needRender;
		Rend2D_A.DrawScanline( (int)line );
		Rend2D_B.DrawScanline( (int)line );

		if ( needRender && line > 0 )
		{
			RenderScreen( LastLine, (int)line );
			LastLine = (int)line;
		}

		if ( needCapture && line > 0 )
		{
			DoCapture( LastCapLine, (int)line );
			LastCapLine = (int)line;
		}

		DispCntA = GPU.GPU2D_A.DispCnt;
		DispCntB = GPU.GPU2D_B.DispCnt;
		MasterBrightnessA = GPU.MasterBrightnessA;
		MasterBrightnessB = GPU.MasterBrightnessB;
		CaptureCnt = GPU.CaptureCnt;

		ScreenSwap[line] = GPU.ScreenSwap ? 1 : 0;

		UpdateAuxInput( (int)line );
	}

	private void UpdateAuxInput( int line )
	{
		uint dispmode = (DispCntA >> 16) & 0x3;
		uint capsel = (CaptureCnt >> 29) & 0x3;
		uint capA = (CaptureCnt >> 24) & 0x1;
		uint capB = (CaptureCnt >> 25) & 0x1;
		bool checkcap = GPU.CaptureEnable && capsel != 0;

		if ( GPU.CaptureEnable && capsel != 1 )
		{
			if ( capA == 0 )
			{
				SrcAOffset[line] = 0;
			}
			else
			{
				int xpos = GPU3D.RenderXPos & 0x1FF;
				SrcAOffset[line] = xpos - ((xpos & 0x100) << 1);
			}
		}

		if ( dispmode == 2 || (checkcap && capB == 0) )
		{
			AuxUsageMask |= 1 << 0;

			int vrambank = (int)((DispCntA >> 18) & 0x3);
			int offset = line * 256;
			if ( dispmode != 2 )
				offset += (int)((CaptureCnt >> 26) & 0x3) << 14;
			offset &= 0xFFFF;

			if ( (GPU.VRAMMap_LCDC & (1u << vrambank)) != 0 )
				Buffer.BlockCopy( GPU.VRAM[vrambank], offset * 2, AuxInputBuffer[0], offset * 2, 512 );
			else
				Array.Clear( AuxInputBuffer[0], offset, 256 );

			AuxInputDirty[0][offset >> 8] = true;
		}

		if ( dispmode == 3 || (checkcap && capB == 1) )
		{
			AuxUsageMask |= 1 << 1;

			Array.Copy( GPU.DispFIFOBuffer, 0, AuxInputBuffer[1], line * 256, 256 );
			AuxInputDirty[1][line] = true;
		}
	}

	private void UploadAuxInput( int layer )
	{
		bool[] dirty = AuxInputDirty[layer];
		for ( int row = 0; row < dirty.Length; )
		{
			if ( !dirty[row] )
			{
				row++;
				continue;
			}

			int first = row;
			while ( row < dirty.Length && dirty[row] )
				dirty[row++] = false;

			int bytes = (row - first) * 512;
			int start = Commands.AddWords( AuxInputBuffer[layer], first * 512, bytes );
			Commands.Record( RenderOp.UploadAuxInput, index: layer, offset: first * 128, start: start, count: bytes / 4 );
		}
	}

	public void DrawSprites( uint line )
	{
		if ( !GpuReady )
			return;

		Rend2D_A.DrawSprites( (int)line );
		Rend2D_B.DrawSprites( (int)line );
	}

	public void Start3DRendering()
	{
		if ( GpuReady )
			Rend3D.RenderFrame();
	}

	private void RenderScreen( int ystart, int yend )
	{
		int vramcap = -1;
		if ( (AuxUsageMask & (1 << 0)) != 0 )
		{
			uint vrambank = (DispCntA >> 18) & 0x3;
			if ( (GPU.VRAMMap_LCDC & (1u << (int)vrambank)) != 0 )
				vramcap = GPU.GetCaptureBlock_LCDC( vrambank << 17 );
		}
		Aux0VRAMCap = vramcap;

		ScreenSection section = new()
		{
			YStart = ystart,
			YEnd = yend,
			ScreensEnabled = GPU.ScreensEnabled
		};

		if ( GPU.ScreensEnabled )
		{
			section.DispModeA = (int)((DispCntA >> 16) & 0x3);
			section.DispModeB = (int)((DispCntB >> 16) & 0x1);
			section.BrightModeA = (MasterBrightnessA >> 14) & 0x3;
			section.BrightModeB = (MasterBrightnessB >> 14) & 0x3;
			section.BrightFactorA = Math.Min( MasterBrightnessA & 0x1F, 16 );
			section.BrightFactorB = Math.Min( MasterBrightnessB & 0x1F, 16 );

			if ( (AuxUsageMask & (1 << 0)) != 0 && vramcap == -1 )
				UploadAuxInput( 0 );
			if ( (AuxUsageMask & (1 << 1)) != 0 )
				UploadAuxInput( 1 );

			if ( section.DispModeA == 2 && vramcap != -1 )
			{
				section.AuxLayer = vramcap >> 2;
				section.AuxIsCapture = true;
			}
			else if ( section.DispModeA >= 2 )
			{
				section.AuxLayer = section.DispModeA - 2;
			}

			section.ScreenSwap = Commands.Ints.Add( ScreenSwap, ystart, yend - ystart );
		}

		Commands.Record( RenderOp.RenderScreen, index: Commands.ScreenSections.Add( section ) );
	}

	public void VBlank()
	{
		if ( !GpuReady )
			return;

		Rend2D_A.VBlank();
		Rend2D_B.VBlank();

		RenderScreen( LastLine, ScreenHeight );

		if ( GPU.CaptureEnable )
			DoCapture( LastCapLine, ScreenHeight );

		LastLine = 0;
		LastCapLine = 0;
	}

	public void SwapBuffers()
	{
		if ( !GpuReady )
			return;

		Commands.Record( RenderOp.SwapBuffers );

		if ( SubmitCommands() >= MaxQueuedFrames )
			NDS.MainThread.Run( ExecutePending );
	}

	private int SubmitCommands()
	{
		lock ( _queueLock )
		{
			_queued.Enqueue( Commands );
			Commands = _free.Count > 0 ? _free.Pop() : new RenderCommandBuffer();
			return _queued.Count;
		}
	}
}
