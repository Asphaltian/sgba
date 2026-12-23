namespace Emulotl.Nds;

public sealed partial class ComputeRenderer
{
	private readonly byte[] _syncPixels = new byte[256 * 256 * 4];

	private void DoCapture( int ystart, int yend )
	{
		int dispmode = (int)((DispCntA >> 16) & 0x3);
		int srcA = (int)((CaptureCnt >> 24) & 0x1);
		int srcB = (int)((CaptureCnt >> 25) & 0x1);
		int srcBblock = (int)((DispCntA >> 18) & 0x3);
		int srcBoffset = dispmode == 2 ? 0 : (int)((CaptureCnt >> 26) & 0x3);
		int dstblock = (int)((CaptureCnt >> 16) & 0x3);
		int dstoffset = (int)((CaptureCnt >> 18) & 0x3);
		int capsize = (int)((CaptureCnt >> 20) & 0x3);
		int dstmode = (int)((CaptureCnt >> 29) & 0x3);
		int eva = (int)Math.Min( CaptureCnt & 0x1F, 16 );
		int evb = (int)Math.Min( (CaptureCnt >> 8) & 0x1F, 16 );

		int dstwidth = capsize == 0 ? 128 : 256;
		int dstheight = capsize == 0 ? 128 : 64 * capsize;

		if ( ystart >= dstheight )
			return;
		if ( yend > dstheight )
			yend = dstheight;

		CaptureSection section = new()
		{
			YEnd = yend,
			Width = dstwidth,
			BufferHeight = dstwidth,
			DstLayer = capsize == 0 ? (dstblock << 2) | dstoffset : dstblock,
			DstMode = dstmode,
			SrcALayer = srcA,
			SrcB = CaptureSourceB.AuxInput,
			SrcBLayer = srcB,
			SrcBOffset = srcB == 0 ? 64 * srcBoffset : 0,
			EVA = eva,
			EVB = evb
		};

		bool useSrcB = dstmode == 1 || (dstmode == 2 && evb > 0);
		if ( useSrcB && Aux0VRAMCap != -1 )
		{
			section.SrcBLayer = srcBblock;

			if ( dstblock == srcBblock )
			{
				if ( dstoffset != srcBoffset )
					Platform.Log( LogLevel.Error, $"Mismatched VRAM offsets on the same bank: bank={dstblock} src={srcBoffset} dst={dstoffset}" );

				section.SrcB = CaptureSourceB.CaptureCopy;
				section.CopyStart = (srcBoffset * 64) + ystart;
				section.CopyEnd = (srcBoffset * 64) + yend;
			}
			else
			{
				section.SrcB = CaptureSourceB.Capture;
			}
		}

		section.DstOffset = capsize == 0 ? 0 : dstoffset * 64;
		section.YStart = ystart - Math.Max( 0, section.DstOffset + ystart - section.BufferHeight );
		section.SrcAOffsets = Commands.Ints.Add( SrcAOffset, section.YStart, yend - section.YStart );

		Commands.Record( RenderOp.Capture, index: Commands.CaptureSections.Add( section ) );
	}

	public void AllocCapture( uint bank, uint start, uint len )
	{
		Rend2D_A.MarkCaptureAllocated();
		Rend2D_B.MarkCaptureAllocated();
	}

	public void SyncVRAMCapture( uint bank, uint start, uint len, bool complete )
	{
		if ( !GpuReady )
			return;

		if ( !complete )
			Platform.Log( LogLevel.Error, "Reading VRAM as it is being captured to" );

		SubmitCommands();
		NDS.MainThread.Run( () => ReadCapture( bank, start, len ) );
	}

	private void ReadCapture( uint bank, uint start, uint len )
	{
		ExecutePending();

		if ( len == 0 )
		{
			DownscaleCapture( 128, (int)((bank << 2) | start) );
			ReadCaptureRows( bank, 128, 0, 128, start );
			GPU.VRAMDirty[bank].SetRange( start * 64, 64 );
			return;
		}

		DownscaleCapture( 256, (int)bank );

		uint pos = start;
		for ( uint i = 0; i < len; )
		{
			uint end = Math.Min( pos + len, 4 );

			ReadCaptureRows( bank, 256, (int)pos * 64, (int)(end - pos) * 64, pos );
			GPU.VRAMDirty[bank].SetRange( pos * 64, (end - pos) * 64 );

			i += end - pos;
			pos = end & 3;
		}
	}

	private void ReadCaptureRows( uint bank, int width, int y, int rows, uint block )
	{
		int count = width * rows;
		_captureSync.GetPixels( (0, y, width, rows), 0, 0, _syncPixels.AsSpan( 0, count * 4 ), ImageFormat.RGBA8888 );

		byte[] vram = GPU.VRAM[bank];
		int dst = (int)block * 0x8000;
		for ( int i = 0; i < count; i++ )
		{
			int src = i * 4;
			int color = _syncPixels[src] | (_syncPixels[src + 1] << 5) | (_syncPixels[src + 2] << 10);
			if ( _syncPixels[src + 3] != 0 )
				color |= 0x8000;

			vram[dst + (i * 2)] = (byte)color;
			vram[dst + (i * 2) + 1] = (byte)(color >> 8);
		}
	}
}
