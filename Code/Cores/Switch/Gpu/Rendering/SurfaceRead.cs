namespace Emulotl.Switch;

public sealed class SurfaceRead( RenderSurface surface )
{
	private volatile bool _isDone;

	public byte[] Pixels { get; } = new byte[surface.PixelWidth * surface.PixelHeight * surface.Kind.HostTexelSize];
	public bool IsDone => _isDone;

	public void Run()
	{
		surface.Host.GetPixels<byte>( (0, 0, surface.PixelWidth, surface.PixelHeight), 0, 0, Pixels, surface.Format );
		_isDone = true;
	}
}
