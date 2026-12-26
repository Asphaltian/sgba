using Sandbox.Rendering;

namespace Emulotl.Gb;

public sealed class GbScreen : IVideoOutput
{
	private const int PixelSize = 4;

	private readonly object _lock = new();
	private readonly ushort[] _published = new ushort[GbVideo.Width * GbVideo.Height];
	private readonly ushort[] _shown = new ushort[GbVideo.Width * GbVideo.Height];
	private readonly byte[] _output = new byte[GbVideo.Width * GbVideo.Height * PixelSize];
	private Color32[] _colors = GbPalette.BuildLcd();
	private Color32[] _streamedColors;
	private bool _hasNewFrame;
	private bool _isClassic = true;

	public ushort[] Pixels { get; } = new ushort[GbVideo.Width * GbVideo.Height];
	public ushort EmptyPixel { get; set; }
	public int Width => GbVideo.Width;
	public int Height => GbVideo.Height;
	public int GpuScale => 1;
	public Texture OutputTexture { get; private set; }
	public CommandList RenderCommandList => null;
	public bool GpuReady => OutputTexture != null;
	public bool RawPreview { get; set; }

	public bool ReproduceClassicFeel
	{
		set
		{
			if ( _isClassic == value )
				return;

			_isClassic = value;
			_colors = value ? GbPalette.BuildLcd() : GbPalette.BuildPlain();
			Show();
		}
	}

	public static GbScreen CreatePresenter()
	{
		GbScreen screen = new();
		screen.InitGpu( 1 );
		return screen;
	}

	public void InitGpu( int scale )
	{
		DisposeGpu();
		OutputTexture = Texture.Create( Width, Height )
			.WithFormat( ImageFormat.RGBA8888 )
			.WithDynamicUsage()
			.WithData( _output )
			.WithName( "gb_screen" )
			.Finish();
	}

	public void DisposeGpu()
	{
		OutputTexture?.Dispose();
		OutputTexture = null;
	}

	public void Fill( ushort pixel ) => Array.Fill( Pixels, pixel );

	public void ClearRest( int line, int column ) => Array.Fill( Pixels, EmptyPixel, line * Width + column, Width - column );

	public void RepeatLast( int line, int column, ushort first )
	{
		int start = line * Width + column;
		Array.Fill( Pixels, column == 0 ? first : Pixels[start - 1], start, Width - column );
	}

	public void Publish()
	{
		lock ( _lock )
		{
			Array.Copy( Pixels, _published, Pixels.Length );
			_hasNewFrame = true;
		}
	}

	public bool UploadAndBuildCommandList()
	{
		if ( !GpuReady )
			return false;

		if ( TakePublished() )
			Show();
		return true;
	}

	public void PresentExternalFrame( ReadOnlySpan<byte> pixels )
	{
		for ( int i = 0; i < _shown.Length; i++ )
			_shown[i] = GbPalette.ReadStreamed( pixels[i * PixelSize], pixels[i * PixelSize + 1], pixels[i * PixelSize + 2] );
		Show();
	}

	public byte[] CaptureScreenshot()
	{
		byte[] pixels = new byte[_output.Length];
		Convert( RawPreview ? _streamedColors ??= GbPalette.BuildStreamed() : _colors, pixels );
		return pixels;
	}

	public void CaptureScreenshotAsync( Action<byte[]> callback ) => callback?.Invoke( CaptureScreenshot() );

	private bool TakePublished()
	{
		lock ( _lock )
		{
			if ( !_hasNewFrame )
				return false;

			Array.Copy( _published, _shown, _shown.Length );
			_hasNewFrame = false;
			return true;
		}
	}

	private void Show()
	{
		Convert( _colors, _output );
		OutputTexture?.Update( _output );
	}

	private void Convert( Color32[] colors, byte[] output )
	{
		for ( int i = 0; i < _shown.Length; i++ )
		{
			Color32 color = colors[_shown[i]];
			output[i * PixelSize] = color.r;
			output[i * PixelSize + 1] = color.g;
			output[i * PixelSize + 2] = color.b;
			output[i * PixelSize + 3] = 0xFF;
		}
	}
}
