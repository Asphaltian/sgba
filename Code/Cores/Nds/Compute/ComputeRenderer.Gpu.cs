namespace Emulotl.Nds;

public sealed partial class ComputeRenderer
{
	public const int ScreenWidth = 256;
	public const int ScreenHeight = 192;

	private readonly GpuBuffer<uint>[] _auxInput = new GpuBuffer<uint>[2];
	private GpuBuffer<int> _screenSwap;
	private GpuBuffer<int> _srcAOffset;

	private Texture _captureCopy;
	private Texture _captureSync;
	private Texture _screenOutput;
	private readonly Texture[] _frontOutput = new Texture[2];
	private readonly Texture[] _screenshot = new Texture[2];

	private ComputeShader _csFinalPass;
	private ComputeShader _csCapture;
	private ComputeShader _csCaptureDownscale;
	private ComputeShader _csCopy;
	private ComputeShader _csScreenshot;

	public bool GpuReady { get; private set; }
	public int Scale { get; private set; } = 1;

	public Texture CaptureOutput128Tex { get; private set; }
	public Texture CaptureOutput256Tex { get; private set; }
	public Texture OutputTex3D => Rend3D.OutputTexture;

	public Texture GetScreenTexture( int screen ) => _frontOutput[screen];

	public void InitGpu( int scale )
	{
		scale = Math.Max( 1, scale );
		if ( GpuReady && Scale == scale )
			return;

		DisposeGpu();
		Scale = scale;

		int width = ScreenWidth * scale;
		int height = ScreenHeight * scale;

		_auxInput[0] = new GpuBuffer<uint>( AuxInputBuffer[0].Length / 2 );
		_auxInput[1] = new GpuBuffer<uint>( AuxInputBuffer[1].Length / 2 );
		_screenSwap = new GpuBuffer<int>( ScreenHeight );
		_srcAOffset = new GpuBuffer<int>( ScreenHeight );
		Array.Fill( AuxInputDirty[0], true );
		Array.Fill( AuxInputDirty[1], true );

		CaptureOutput128Tex = CreateTextureArray( 128 * scale, 128 * scale, 16 );
		CaptureOutput256Tex = CreateTextureArray( 256 * scale, 256 * scale, 4 );
		_captureCopy = CreateTexture( 256 * scale, 256 * scale );
		_captureSync = CreateTexture( 256, 256 );
		_screenOutput = CreateTextureArray( width, height, 2 );
		_frontOutput[0] = CreateTexture( width, height );
		_frontOutput[1] = CreateTexture( width, height );
		_screenshot[0] = CreateTexture( ScreenWidth, ScreenHeight );
		_screenshot[1] = CreateTexture( ScreenWidth, ScreenHeight );

		_csFinalPass = new ComputeShader( "shaders/nds2d_finalpass.shader" );
		_csCapture = new ComputeShader( "shaders/nds2d_capture.shader" );
		_csCaptureDownscale = new ComputeShader( "shaders/nds2d_capturedownscale.shader" );
		_csCopy = new ComputeShader( "shaders/nds2d_copy.shader" );
		_csScreenshot = new ComputeShader( "shaders/nds2d_screenshot.shader" );

		Rend2D_A.InitGpu( scale );
		Rend2D_B.InitGpu( scale );
		Rend3D.InitGpu( scale );

		GpuReady = true;

		Reset();
		GPU.ResetVRAMCache();
	}

	public static Texture CreateTexture( int width, int height )
	{
		return Texture.CreateRenderTarget()
			.WithSize( width, height )
			.WithFormat( ImageFormat.RGBA8888 )
			.WithUAVBinding()
			.Create();
	}

	private static Texture CreateTextureArray( int width, int height, int count )
	{
		return Texture.CreateArray( width, height, count, ImageFormat.RGBA8888 )
			.WithUAVBinding()
			.Finish();
	}

	public void DisposeGpu()
	{
		if ( !GpuReady )
			return;

		GPU.SyncAllVRAMCaptures();
		GpuReady = false;

		Commands.Clear();
		lock ( _queueLock )
		{
			while ( _queued.TryDequeue( out RenderCommandBuffer commands ) )
				Recycle( commands );
		}

		for ( int i = 0; i < 2; i++ )
		{
			_auxInput[i].Dispose();
			_auxInput[i] = null;
			_frontOutput[i].Dispose();
			_frontOutput[i] = null;
			_screenshot[i].Dispose();
			_screenshot[i] = null;
		}

		_screenSwap.Dispose();
		_srcAOffset.Dispose();
		CaptureOutput128Tex.Dispose();
		CaptureOutput256Tex.Dispose();
		_captureCopy.Dispose();
		_captureSync.Dispose();
		_screenOutput.Dispose();

		_screenSwap = null;
		_srcAOffset = null;
		CaptureOutput128Tex = null;
		CaptureOutput256Tex = null;
		_captureCopy = null;
		_captureSync = null;
		_screenOutput = null;
		_csFinalPass = null;
		_csCapture = null;
		_csCaptureDownscale = null;
		_csCopy = null;
		_csScreenshot = null;

		Rend2D_A.DisposeGpu();
		Rend2D_B.DisposeGpu();
		Rend3D.DisposeGpu();
	}

	private void Recycle( RenderCommandBuffer commands )
	{
		commands.Clear();
		_free.Push( commands );
	}

	public void ExecutePending()
	{
		while ( GpuReady )
		{
			RenderCommandBuffer commands;
			lock ( _queueLock )
			{
				if ( !_queued.TryDequeue( out commands ) )
					return;
			}

			Execute( commands );

			lock ( _queueLock )
				Recycle( commands );
		}
	}

	private void Execute( RenderCommandBuffer commands )
	{
		for ( int i = 0; i < commands.Commands.Count; i++ )
		{
			ref RenderCommand command = ref commands.Commands[i];
			switch ( command.Op )
			{
				case RenderOp.UploadAuxInput:
					_auxInput[command.Index].SetData( commands.Words.Slice( command.Start, command.Count ), command.Offset );
					break;
				case RenderOp.RenderScreen:
					ExecuteRenderScreen( commands, commands.ScreenSections[command.Index] );
					break;
				case RenderOp.Capture:
					ExecuteCapture( commands, commands.CaptureSections[command.Index] );
					break;
				case RenderOp.ResetTextures:
				case RenderOp.UploadTexture:
				case RenderOp.UploadClearBitmap:
				case RenderOp.Render3D:
					Rend3D.Execute( commands, command );
					break;
				case RenderOp.SwapBuffers:
					Copy( _screenOutput, 0, _frontOutput[0], 0, ScreenHeight );
					Copy( _screenOutput, 1, _frontOutput[1], 0, ScreenHeight );
					break;
				default:
					(command.Unit == 0 ? Rend2D_A : Rend2D_B).Execute( commands, command );
					break;
			}
		}
	}

	private void ExecuteRenderScreen( RenderCommandBuffer commands, in ScreenSection section )
	{
		if ( section.ScreensEnabled )
			_screenSwap.SetData( commands.Ints.Slice( section.ScreenSwap, section.YEnd - section.YStart ), section.YStart );

		RenderAttributes attributes = _csFinalPass.Attributes;
		attributes.Set( "MainInputTexA", Rend2D_A.OutputTexture );
		attributes.Set( "MainInputTexB", Rend2D_B.OutputTexture );
		attributes.Set( "AuxInput", _auxInput[section.AuxIsCapture ? 0 : section.AuxLayer] );
		attributes.Set( "Capture256Tex", CaptureOutput256Tex );
		attributes.Set( "ScreenSwap", _screenSwap );
		attributes.Set( "OutputTex", _screenOutput );
		attributes.Set( "uScaleFactor", Scale );
		attributes.Set( "uYStart", section.YStart );
		attributes.Set( "uYEnd", section.YEnd );
		attributes.Set( "uScreensEnabled", section.ScreensEnabled ? 1 : 0 );
		attributes.Set( "uAuxIsCapture", section.AuxIsCapture ? 1 : 0 );
		attributes.Set( "uAuxLayer", section.AuxLayer );
		attributes.Set( "uDispModeA", section.DispModeA );
		attributes.Set( "uDispModeB", section.DispModeB );
		attributes.Set( "uBrightModeA", section.BrightModeA );
		attributes.Set( "uBrightModeB", section.BrightModeB );
		attributes.Set( "uBrightFactorA", section.BrightFactorA );
		attributes.Set( "uBrightFactorB", section.BrightFactorB );
		_csFinalPass.Dispatch( ScreenWidth * Scale, (section.YEnd - section.YStart) * Scale, 1 );
	}

	private void ExecuteCapture( RenderCommandBuffer commands, in CaptureSection section )
	{
		if ( section.SrcB == CaptureSourceB.CaptureCopy )
		{
			Copy( CaptureOutput256Tex, section.SrcBLayer, _captureCopy, section.CopyStart, Math.Min( section.CopyEnd, 256 ) );
			Copy( CaptureOutput256Tex, section.SrcBLayer, _captureCopy, 0, section.CopyEnd - 256 );
		}

		int lines = section.YEnd - section.YStart;
		_srcAOffset.SetData( commands.Ints.Slice( section.SrcAOffsets, lines ), section.YStart );

		RenderAttributes attributes = _csCapture.Attributes;
		attributes.Set( "InputTexA", section.SrcALayer != 0 ? OutputTex3D : Rend2D_A.OutputTexture );
		attributes.Set( "AuxInput", _auxInput[section.SrcB == CaptureSourceB.AuxInput ? section.SrcBLayer : 0] );
		attributes.Set( "CaptureCopy", _captureCopy );
		attributes.Set( "CaptureOut128", CaptureOutput128Tex );
		attributes.Set( "CaptureOut256", CaptureOutput256Tex );
		attributes.Set( "SrcAOffset", _srcAOffset );
		attributes.Set( "uScaleFactor", Scale );
		attributes.Set( "uYStart", section.YStart );
		attributes.Set( "uYEnd", section.YEnd );
		attributes.Set( "uWidth", section.Width );
		attributes.Set( "uBufferHeight", section.BufferHeight );
		attributes.Set( "uDstLayer", section.DstLayer );
		attributes.Set( "uDstOffset", section.DstOffset );
		attributes.Set( "uDstMode", section.DstMode );
		attributes.Set( "uSrcALayer", section.SrcALayer );
		attributes.Set( "uSrcBType", (int)section.SrcB );
		attributes.Set( "uSrcBLayer", section.SrcBLayer );
		attributes.Set( "uSrcBOffset", section.SrcBOffset );
		attributes.Set( "uEVA", section.EVA );
		attributes.Set( "uEVB", section.EVB );
		_csCapture.Dispatch( section.Width * Scale, lines * Scale, 1 );
	}

	private void Copy( Texture source, int layer, Texture target, int ystart, int yend )
	{
		if ( ystart >= yend )
			return;

		RenderAttributes attributes = _csCopy.Attributes;
		attributes.Set( "Source", source );
		attributes.Set( "Target", target );
		attributes.Set( "uSourceLayer", layer );
		attributes.Set( "uYStart", ystart * Scale );
		attributes.Set( "uWidth", target.Width );
		attributes.Set( "uHeight", yend * Scale );
		_csCopy.Dispatch( target.Width, (yend - ystart) * Scale, 1 );
	}

	public Texture RenderScreenshot( int screen )
	{
		RenderAttributes attributes = _csScreenshot.Attributes;
		attributes.Set( "Source", _frontOutput[screen] );
		attributes.Set( "Target", _screenshot[screen] );
		attributes.Set( "uScaleFactor", Scale );
		_csScreenshot.Dispatch( ScreenWidth, ScreenHeight, 1 );
		return _screenshot[screen];
	}

	private void DownscaleCapture( int size, int layer )
	{
		RenderAttributes attributes = _csCaptureDownscale.Attributes;
		attributes.Set( "Source", size == 128 ? CaptureOutput128Tex : CaptureOutput256Tex );
		attributes.Set( "Target", _captureSync );
		attributes.Set( "uSourceLayer", layer );
		attributes.Set( "uScaleFactor", Scale );
		attributes.Set( "uSize", size );
		_csCaptureDownscale.Dispatch( size, size, 1 );
	}
}
