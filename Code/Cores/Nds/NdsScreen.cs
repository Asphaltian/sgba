using Sandbox.Rendering;

namespace Emulotl.Nds;

public sealed class NdsScreen : IVideoOutput
{
	private readonly ComputeRenderer _renderer;
	private readonly int _screen;

	public NdsScreen( ComputeRenderer renderer, int screen )
	{
		_renderer = renderer;
		_screen = screen;
	}

	public int Width => ComputeRenderer.ScreenWidth;
	public int Height => ComputeRenderer.ScreenHeight;
	public int GpuScale => _renderer.Scale;
	public Texture OutputTexture => _renderer.GetScreenTexture( _screen );
	public CommandList RenderCommandList => null;
	public bool GpuReady => _renderer.GpuReady;
	public bool RawPreview { get; set; }

	public void InitGpu( int scale ) => _renderer.InitGpu( scale );

	public void DisposeGpu() => _renderer.DisposeGpu();

	public bool UploadAndBuildCommandList()
	{
		if ( !GpuReady )
			return false;

		_renderer.ExecutePending();
		return true;
	}

	public void PresentExternalFrame( ReadOnlySpan<byte> pixels ) { }

	public byte[] CaptureScreenshot()
	{
		if ( !GpuReady )
			return null;

		byte[] pixels = new byte[Width * Height * 4];
		_renderer.RenderScreenshot( _screen ).GetPixels( (0, 0, Width, Height), 0, 0, pixels.AsSpan(), ImageFormat.RGBA8888 );
		return pixels;
	}

	public void CaptureScreenshotAsync( Action<byte[]> callback )
	{
		if ( !GpuReady )
		{
			callback?.Invoke( null );
			return;
		}

		_renderer.RenderScreenshot( _screen ).GetPixelsAsync<byte>( pixels => callback?.Invoke( pixels.ToArray() ), ImageFormat.RGBA8888, (0, 0, Width, Height) );
	}

	public void ApplyDisplayOptions( in DisplayOptions options ) { }
}
