namespace Emulotl.Nds;

public sealed partial class ComputeRenderer3D
{
	private const int BinStride = 2048 / 32;
	private const int CoarseBinStride = BinStride / 32;
	private const int CoarseTileCountX = 8;
	private const int BinResultHeaderUints = MaxVariants * 4 + MaxVariants + 4;
	private const uint SortWorkArgIndex = MaxVariants;

	private int Scale = 1;
	private int _screenWidth, _screenHeight;
	private int _tileSize;
	private int _coarseTileW, _coarseTileH;
	private int _tilesPerLine, _tileLines;
	private int _maxWorkTiles, _maxYSpanIndices;

	private GpuBuffer<uint> _metaBuffer;
	private GpuBuffer<RenderPolygonGpu> _renderPolygonBuffer;
	private GpuBuffer<SpanSetupY> _ySpanSetupBuffer;
	private GpuBuffer<SpanSetupX> _xSpanSetupBuffer;
	private GpuBuffer<SetupIndices> _ySpanIndicesBuffer;
	private GpuBuffer<uint> _binResultBuffer;
	private GpuBuffer<uint> _workDescBuffer;
	private readonly GpuBuffer<uint>[] _tileMemory = new GpuBuffer<uint>[3];
	private GpuBuffer<uint> _finalTileBuffer;
	private GpuBuffer<GpuBuffer.IndirectDispatchArguments> _indirectArgs;
	private readonly GpuBuffer<uint>[] _clearBitmap = new GpuBuffer<uint>[2];
	private readonly Dictionary<int, GpuBuffer<uint>> _textures = [];
	private GpuBuffer<uint> _noTexture;

	private ComputeShader _csClearCoarseBinMask;
	private ComputeShader _csClearIndirectWorkCount;
	private ComputeShader _csInterpSpans;
	private ComputeShader _csBinCombined;
	private ComputeShader _csCalcWorkOffset;
	private ComputeShader _csSortWork;
	private ComputeShader _csRaster;
	private ComputeShader _csDepthBlend;
	private ComputeShader _csFinalPass;

	private readonly RenderAttributes _attributes = new();

	public Texture OutputTexture { get; private set; }

	public void InitGpu( int scale )
	{
		ComputeDimensions( scale );

		_metaBuffer = new GpuBuffer<uint>( _meta.Length );
		_renderPolygonBuffer = new GpuBuffer<RenderPolygonGpu>( _renderPolygons.Length );
		_ySpanSetupBuffer = new GpuBuffer<SpanSetupY>( MaxYSpanSetups );
		_ySpanIndicesBuffer = new GpuBuffer<SetupIndices>( _maxYSpanIndices );
		_xSpanSetupBuffer = new GpuBuffer<SpanSetupX>( _maxYSpanIndices );

		int tiles = _tilesPerLine * _tileLines;
		_binResultBuffer = new GpuBuffer<uint>( BinResultHeaderUints + tiles * (CoarseBinStride + BinStride + BinStride) );
		_workDescBuffer = new GpuBuffer<uint>( _maxWorkTiles * 2 * 2 );

		for ( int i = 0; i < _tileMemory.Length; i++ )
			_tileMemory[i] = new GpuBuffer<uint>( _tileSize * _tileSize * _maxWorkTiles );

		_finalTileBuffer = new GpuBuffer<uint>( 3 * 2 * _screenWidth * _screenHeight );

		_indirectArgs = new GpuBuffer<GpuBuffer.IndirectDispatchArguments>(
			MaxVariants + 1, GpuBuffer.UsageFlags.Structured | GpuBuffer.UsageFlags.IndirectDrawArguments );

		_clearBitmap[0] = new GpuBuffer<uint>( ClearBitmapSize );
		_clearBitmap[1] = new GpuBuffer<uint>( ClearBitmapSize );
		_noTexture = new GpuBuffer<uint>( 1 );

		OutputTexture = ComputeRenderer.CreateTexture( _screenWidth, _screenHeight );

		_csClearCoarseBinMask = new ComputeShader( "shaders/nds3d_clearcoarsebinmask.shader" );
		_csClearIndirectWorkCount = new ComputeShader( "shaders/nds3d_clearindirectworkcount.shader" );
		_csInterpSpans = new ComputeShader( "shaders/nds3d_interpspans.shader" );
		_csBinCombined = new ComputeShader( "shaders/nds3d_bincombined.shader" );
		_csCalcWorkOffset = new ComputeShader( "shaders/nds3d_calcworkoffset.shader" );
		_csSortWork = new ComputeShader( "shaders/nds3d_sortwork.shader" );
		_csRaster = new ComputeShader( "shaders/nds3d_raster.shader" );
		_csDepthBlend = new ComputeShader( "shaders/nds3d_depthblend.shader" );
		_csFinalPass = new ComputeShader( "shaders/nds3d_finalpass.shader" );
	}

	private static int GetMSBit( int value )
	{
		int bit = 0;
		for ( int b = 1; b <= value; b <<= 1 )
			bit = b;
		return bit;
	}

	private void ComputeDimensions( int scale )
	{
		Scale = scale;
		_screenWidth = 256 * scale;
		_screenHeight = 192 * scale;

		int tileScale = GetMSBit( 2 * scale / 9 ) << 1;
		if ( tileScale == 0 )
			tileScale = 1;

		_tileSize = Math.Min( 8 * tileScale, 32 );
		int coarseTileCountY = _tileSize < 32 ? 4 : 6;
		_coarseTileW = CoarseTileCountX * _tileSize;
		_coarseTileH = coarseTileCountY * _tileSize;

		_tilesPerLine = _screenWidth / _tileSize;
		_tileLines = _screenHeight / _tileSize;

		_maxWorkTiles = _tilesPerLine * _tileLines * 16;
		_maxYSpanIndices = 64 * 2048 * scale;
	}

	public void DisposeGpu()
	{
		_metaBuffer.Dispose();
		_renderPolygonBuffer.Dispose();
		_ySpanSetupBuffer.Dispose();
		_xSpanSetupBuffer.Dispose();
		_ySpanIndicesBuffer.Dispose();
		_binResultBuffer.Dispose();
		_workDescBuffer.Dispose();
		_finalTileBuffer.Dispose();
		_indirectArgs.Dispose();
		_noTexture.Dispose();
		OutputTexture.Dispose();
		_metaBuffer = null;
		_renderPolygonBuffer = null;
		_ySpanSetupBuffer = null;
		_xSpanSetupBuffer = null;
		_ySpanIndicesBuffer = null;
		_binResultBuffer = null;
		_workDescBuffer = null;
		_finalTileBuffer = null;
		_indirectArgs = null;
		_noTexture = null;
		OutputTexture = null;

		for ( int i = 0; i < _tileMemory.Length; i++ )
		{
			_tileMemory[i].Dispose();
			_tileMemory[i] = null;
		}

		for ( int i = 0; i < _clearBitmap.Length; i++ )
		{
			_clearBitmap[i].Dispose();
			_clearBitmap[i] = null;
		}

		DisposeTextures();

		_csClearCoarseBinMask = null;
		_csClearIndirectWorkCount = null;
		_csInterpSpans = null;
		_csBinCombined = null;
		_csCalcWorkOffset = null;
		_csSortWork = null;
		_csRaster = null;
		_csDepthBlend = null;
		_csFinalPass = null;
	}

	private void DisposeTextures()
	{
		foreach ( GpuBuffer<uint> texture in _textures.Values )
			texture.Dispose();
		_textures.Clear();
	}
}
