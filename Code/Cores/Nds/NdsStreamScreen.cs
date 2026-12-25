using Sandbox.Rendering;

namespace Emulotl.Nds;

public sealed class NdsStreamScreen : IVideoOutput
{
	public int Width => NdsConstants.ScreenWidth;
	public int Height => NdsConstants.ScreenHeight;
	public int GpuScale => 1;
	public Texture OutputTexture { get; private set; }
	public CommandList RenderCommandList => null;
	public bool GpuReady => OutputTexture != null;
	public bool RawPreview { get; set; }

	public NdsStreamScreen() => InitGpu( 1 );

	public void InitGpu( int scale )
	{
		DisposeGpu();
		OutputTexture = Texture.Create( Width, Height )
			.WithFormat( ImageFormat.RGBA8888 )
			.WithDynamicUsage()
			.WithData( new byte[Width * Height * 4] )
			.WithName( "nds_stream_screen" )
			.Finish();
	}

	public void DisposeGpu()
	{
		OutputTexture?.Dispose();
		OutputTexture = null;
	}

	public bool UploadAndBuildCommandList() => GpuReady;

	public void PresentExternalFrame( ReadOnlySpan<byte> pixels ) => OutputTexture?.Update( pixels );

	public byte[] CaptureScreenshot() => null;

	public void CaptureScreenshotAsync( Action<byte[]> callback ) => callback?.Invoke( null );

	public void ApplyDisplayOptions( in DisplayOptions options ) { }
}
