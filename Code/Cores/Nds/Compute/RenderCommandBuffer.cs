namespace Emulotl.Nds;

public enum RenderOp : byte
{
	UploadVramBG,
	UploadVramOBJ,
	UploadPalBG,
	UploadPalOBJ,
	UploadLayerConfig,
	UploadSpriteConfig,
	PrerenderLayer,
	PrerenderSprites,
	RenderSprites,
	RenderLayers,
	FillLayers,
	UploadAuxInput,
	RenderScreen,
	Capture,
	ResetTextures,
	UploadTexture,
	UploadClearBitmap,
	Render3D,
	SwapBuffers
}

public struct RenderCommand
{
	public RenderOp Op;
	public int Unit;
	public int Index;
	public int Offset;
	public int Start;
	public int Count;
}

public struct SpriteSection
{
	public int YStart, YEnd;
	public int NumSprites;
	public bool Window;
	public bool Mosaic;
	public int MosaicLines;
}

public struct LayerSection
{
	public int YStart, YEnd;
	public int Scanlines;
	public sCompositorConfig Compositor;
}

public struct ScreenSection
{
	public int YStart, YEnd;
	public bool ScreensEnabled;
	public int AuxLayer;
	public bool AuxIsCapture;
	public int DispModeA, DispModeB;
	public int BrightModeA, BrightModeB;
	public int BrightFactorA, BrightFactorB;
	public int ScreenSwap;
}

public enum CaptureSourceB
{
	AuxInput,
	Capture,
	CaptureCopy
}

public struct CaptureSection
{
	public int YStart, YEnd;
	public int Width;
	public int BufferHeight;
	public int DstLayer;
	public int DstOffset;
	public int DstMode;
	public int SrcALayer;
	public CaptureSourceB SrcB;
	public int SrcBLayer;
	public int SrcBOffset;
	public int EVA, EVB;
	public int SrcAOffsets;
	public int CopyStart, CopyEnd;
}

public struct TextureUpload
{
	public int Texture;
	public int Width, Height, Layers;
	public int Layer;
	public int Data;
}

public struct RenderVariant
{
	public int Texture;
	public int Sampler;
	public int Width, Height;
	public int BlendMode;
	public int CaptureYOffset;

	public readonly bool Matches( in RenderVariant other ) =>
		Texture == other.Texture && Sampler == other.Sampler && BlendMode == other.BlendMode && CaptureYOffset == other.CaptureYOffset;
}

public struct Frame3D
{
	public int Meta;
	public int Polygons, NumPolygons;
	public int YSpans, NumYSpans;
	public int SetupIndices, NumSetupIndices;
	public int Variants, NumVariants;
	public bool WBuffer;
	public uint DispCnt;
}

public sealed class RenderCommandBuffer
{
	public readonly RenderPool<RenderCommand> Commands = new();
	public readonly RenderPool<uint> Words = new();
	public readonly RenderPool<int> Ints = new();
	public readonly RenderPool<sBGConfig> LayerConfigs = new();
	public readonly RenderPool<sOAM> Sprites = new();
	public readonly RenderPool<Vec4i> Rotscales = new();
	public readonly RenderPool<sScanline> Scanlines = new();
	public readonly RenderPool<SpriteSection> SpriteSections = new();
	public readonly RenderPool<LayerSection> LayerSections = new();
	public readonly RenderPool<ScreenSection> ScreenSections = new();
	public readonly RenderPool<CaptureSection> CaptureSections = new();
	public readonly RenderPool<TextureUpload> TextureUploads = new();
	public readonly RenderPool<Frame3D> Frames3D = new();
	public readonly RenderPool<RenderPolygonGpu> Polygons = new();
	public readonly RenderPool<SpanSetupY> YSpans = new();
	public readonly RenderPool<SetupIndices> SetupIndices = new();
	public readonly RenderPool<RenderVariant> Variants = new();

	public void Clear()
	{
		Commands.Clear();
		Words.Clear();
		Ints.Clear();
		LayerConfigs.Clear();
		Sprites.Clear();
		Rotscales.Clear();
		Scanlines.Clear();
		SpriteSections.Clear();
		LayerSections.Clear();
		ScreenSections.Clear();
		CaptureSections.Clear();
		TextureUploads.Clear();
		Frames3D.Clear();
		Polygons.Clear();
		YSpans.Clear();
		SetupIndices.Clear();
		Variants.Clear();
	}

	public int AddWords( Array source, int byteOffset, int byteCount )
	{
		int start = Words.Allocate( byteCount / 4 );
		Buffer.BlockCopy( source, byteOffset, Words.Items, start * 4, byteCount );
		return start;
	}

	public void Record( RenderOp op, int unit = 0, int index = 0, int offset = 0, int start = 0, int count = 0 )
	{
		Commands.Add( new RenderCommand { Op = op, Unit = unit, Index = index, Offset = offset, Start = start, Count = count } );
	}
}
