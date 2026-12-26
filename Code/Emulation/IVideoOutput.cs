using Sandbox.Rendering;

namespace Emulotl;

public interface IVideoOutput
{
	int Width { get; }
	int Height { get; }
	int GpuScale { get; }
	Texture OutputTexture { get; }
	CommandList RenderCommandList { get; }
	bool GpuReady { get; }
	bool IsWaiting => false;
	bool RawPreview { get; set; }
	bool ReproduceClassicFeel { set { } }

	void InitGpu( int scale );
	void DisposeGpu();
	void TakeFrame() { }
	bool UploadAndBuildCommandList();
	void PresentExternalFrame( ReadOnlySpan<byte> pixels );
	byte[] CaptureScreenshot();
	void CaptureScreenshotAsync( Action<byte[]> callback );
}
