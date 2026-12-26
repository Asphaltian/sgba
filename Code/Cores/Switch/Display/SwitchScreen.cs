using Sandbox.Rendering;

namespace Emulotl.Switch;

public sealed class SwitchScreen : IVideoOutput
{
	private readonly object _lock = new();
	private PlanPlayer _player;
	private byte[] _pixels = new byte[Display.Width * Display.Height * FrameImage.PixelSize];
	private bool _hasNewPixels;

	public int Width => Display.Width;
	public int Height => Display.Height;
	public int GpuScale { get; private set; } = 1;
	public Texture OutputTexture { get; private set; }
	public CommandList RenderCommandList => null;
	public bool GpuReady => OutputTexture != null;
	public bool IsWaiting => _player is { IsWaiting: true };
	public bool RawPreview { get; set; }
	public PlanQueue Plans { get; set; }

	public void InitGpu( int scale )
	{
		DisposeGpu();
		GpuScale = scale;
		OutputTexture = Texture.CreateRenderTarget()
			.WithSize( Width, Height )
			.WithFormat( ImageFormat.RGBA8888 )
			.WithUAVBinding( false )
			.Create( "switch_screen" );
		OutputTexture.Update( _pixels );
	}

	public void DisposeGpu()
	{
		_player?.Dispose();
		_player = null;
		OutputTexture?.Dispose();
		OutputTexture = null;
	}

	public void Publish( FrameImage image )
	{
		lock ( _lock )
		{
			_pixels = image.Exchange( _pixels );
			_hasNewPixels = true;
		}
	}

	public void TakeFrame() => Plans?.TakeFrame();

	public bool UploadAndBuildCommandList()
	{
		if ( !GpuReady )
			return false;

		lock ( _lock )
		{
			if ( _hasNewPixels )
				OutputTexture.Update( _pixels );
			_hasNewPixels = false;
		}

		PlayPlans( PlanScope.Taken );
		return Plans is null || !Plans.TryPeek( PlanScope.Taken, out _ );
	}

	public void PlayPlans( PlanScope scope )
	{
		PlanQueue plans = Plans;
		if ( _player is not null && _player.Queue != plans )
		{
			_player.Dispose();
			_player = null;
		}

		if ( _player is null && (plans is null || plans.StoredBatches.Count == 0 && !plans.TryPeek( scope, out _ )) )
			return;

		_player ??= new PlanPlayer( plans );
		_player.Play( OutputTexture, scope );
	}

	public void PresentExternalFrame( ReadOnlySpan<byte> pixels ) => OutputTexture?.Update( pixels );

	public byte[] CaptureScreenshot()
	{
		if ( !GpuReady )
			return null;

		byte[] pixels = new byte[Width * Height * FrameImage.PixelSize];
		OutputTexture.GetPixels( (0, 0, Width, Height), 0, 0, pixels.AsSpan(), ImageFormat.RGBA8888 );
		return pixels;
	}

	public void CaptureScreenshotAsync( Action<byte[]> callback )
	{
		if ( GpuReady )
			OutputTexture.GetPixelsAsync<byte>( pixels => callback?.Invoke( pixels.ToArray() ), ImageFormat.RGBA8888, (0, 0, Width, Height) );
		else
			callback?.Invoke( null );
	}
}
