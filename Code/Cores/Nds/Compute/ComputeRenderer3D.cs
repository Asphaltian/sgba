namespace Emulotl.Nds;

public sealed partial class ComputeRenderer3D
{
	private const int MaxYSpanSetups = 6144 * 2;
	private const int ClearBitmapSize = 256 * 256;

	private readonly GPU3D GPU3D;
	private readonly GPU GPU;
	private readonly ComputeRenderer Parent;
	private readonly TextureCache Texcache;

	private readonly RenderPolygonGpu[] _renderPolygons = new RenderPolygonGpu[2048];
	private readonly SpanSetupY[] _ySpanSetups = new SpanSetupY[MaxYSpanSetups];
	private readonly List<SetupIndices> _ySpanIndices = [];
	private readonly int[,] _scaledPositions = new int[10, 2];
	private readonly uint[] _meta = new uint[148];
	private int _numYSpans;

	private int ClearBitmapDirty;

	public ComputeRenderer3D( GPU3D gpu3d, GPU gpu, ComputeRenderer parent )
	{
		GPU3D = gpu3d;
		GPU = gpu;
		Parent = parent;
		Texcache = new TextureCache( gpu, parent );
	}

	private RenderCommandBuffer Commands => Parent.Commands;

	public void Reset()
	{
		Texcache.Reset();
		ClearBitmapDirty = 0x3;
	}
}
