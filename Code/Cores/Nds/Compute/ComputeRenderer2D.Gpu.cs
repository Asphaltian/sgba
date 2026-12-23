namespace Emulotl.Nds;

public sealed partial class ComputeRenderer2D
{
	private const int LayerTextureSize = 1024;
	private const int SpriteTextureWidth = 1024;
	private const int SpriteCellSize = 64;
	private const int SpritesPerRow = 16;
	private const int SpriteTextureHeight = 128 / SpritesPerRow * SpriteCellSize;

	private int Scale = 1;

	private GpuBuffer<uint> _vramBG;
	private GpuBuffer<uint> _vramOBJ;
	private GpuBuffer<uint> _palBG;
	private GpuBuffer<uint> _palOBJ;
	private GpuBuffer<sBGConfig> _layerConfig;
	private GpuBuffer<sOAM> _spriteConfig;
	private GpuBuffer<Vec4i> _rotscale;
	private GpuBuffer<sScanline> _scanlines;
	private GpuBuffer<int> _mosaicLine;
	private GpuBuffer<int> _mosaicTable;

	private readonly Texture[] _bgLayer = new Texture[4];
	private Texture _spriteTex;
	private Texture _objColor;
	private Texture _objFlags;

	private ComputeShader _csLayerPre;
	private ComputeShader _csSpritePre;
	private ComputeShader _csSprite;
	private ComputeShader _csCompositor;

	public Texture OutputTexture { get; private set; }

	public void InitGpu( int scale )
	{
		Scale = scale;

		int width = ScreenWidth * scale;
		int height = ScreenHeight * scale;

		_vramBG = new GpuBuffer<uint>( BGVRAM.Length / 4 );
		_vramOBJ = new GpuBuffer<uint>( OBJVRAM.Length / 4 );
		_palBG = new GpuBuffer<uint>( BGPaletteRows * 128 );
		_palOBJ = new GpuBuffer<uint>( OBJPaletteRows * 128 );
		_layerConfig = new GpuBuffer<sBGConfig>( 4 );
		_spriteConfig = new GpuBuffer<sOAM>( 128 );
		_rotscale = new GpuBuffer<Vec4i>( 32 );
		_scanlines = new GpuBuffer<sScanline>( ScreenHeight );
		_mosaicLine = new GpuBuffer<int>( ScreenHeight );
		_mosaicTable = new GpuBuffer<int>( 256 * 16 );
		_mosaicTable.SetData( BuildMosaicTable() );

		for ( int layer = 0; layer < 4; layer++ )
			_bgLayer[layer] = ComputeRenderer.CreateTexture( LayerTextureSize, LayerTextureSize );

		_spriteTex = ComputeRenderer.CreateTexture( SpriteTextureWidth, SpriteTextureHeight );
		_objColor = ComputeRenderer.CreateTexture( width, height );
		_objFlags = ComputeRenderer.CreateTexture( width, height );
		OutputTexture = ComputeRenderer.CreateTexture( width, height );

		_csLayerPre = new ComputeShader( "shaders/nds2d_layerpre.shader" );
		_csSpritePre = new ComputeShader( "shaders/nds2d_spritepre.shader" );
		_csSprite = new ComputeShader( "shaders/nds2d_sprite.shader" );
		_csCompositor = new ComputeShader( "shaders/nds2d_compositor.shader" );
	}

	private static int[] BuildMosaicTable()
	{
		int[] table = new int[256 * 16];
		for ( int size = 0; size < 16; size++ )
		{
			int offset = 0;
			for ( int x = 0; x < 256; x++ )
			{
				table[(size * 256) + x] = offset;
				offset = offset == size ? 0 : offset + 1;
			}
		}
		return table;
	}

	public void DisposeGpu()
	{
		_vramBG.Dispose();
		_vramOBJ.Dispose();
		_palBG.Dispose();
		_palOBJ.Dispose();
		_layerConfig.Dispose();
		_spriteConfig.Dispose();
		_rotscale.Dispose();
		_scanlines.Dispose();
		_mosaicLine.Dispose();
		_mosaicTable.Dispose();
		_vramBG = null;
		_vramOBJ = null;
		_palBG = null;
		_palOBJ = null;
		_layerConfig = null;
		_spriteConfig = null;
		_rotscale = null;
		_scanlines = null;
		_mosaicLine = null;
		_mosaicTable = null;

		for ( int layer = 0; layer < 4; layer++ )
		{
			_bgLayer[layer].Dispose();
			_bgLayer[layer] = null;
		}

		_spriteTex.Dispose();
		_objColor.Dispose();
		_objFlags.Dispose();
		OutputTexture.Dispose();
		_spriteTex = null;
		_objColor = null;
		_objFlags = null;
		OutputTexture = null;

		_csLayerPre = null;
		_csSpritePre = null;
		_csSprite = null;
		_csCompositor = null;
	}

	public void Execute( RenderCommandBuffer commands, in RenderCommand command )
	{
		switch ( command.Op )
		{
			case RenderOp.UploadVramBG:
				_vramBG.SetData( commands.Words.Slice( command.Start, command.Count ), command.Offset );
				break;
			case RenderOp.UploadVramOBJ:
				_vramOBJ.SetData( commands.Words.Slice( command.Start, command.Count ), command.Offset );
				break;
			case RenderOp.UploadPalBG:
				_palBG.SetData( commands.Words.Slice( command.Start, command.Count ) );
				break;
			case RenderOp.UploadPalOBJ:
				_palOBJ.SetData( commands.Words.Slice( command.Start, command.Count ) );
				break;
			case RenderOp.UploadLayerConfig:
				_layerConfig.SetData( commands.LayerConfigs.Slice( command.Start, command.Count ) );
				break;
			case RenderOp.UploadSpriteConfig:
				_rotscale.SetData( commands.Rotscales.Slice( command.Index, 32 ) );
				if ( command.Count > 0 )
					_spriteConfig.SetData( commands.Sprites.Slice( command.Start, command.Count ) );
				break;
			case RenderOp.PrerenderLayer:
				PrerenderLayer( command.Index, command.Start, command.Count );
				break;
			case RenderOp.PrerenderSprites:
				PrerenderSprites( command.Count );
				break;
			case RenderOp.RenderSprites:
				ExecuteSprites( commands, commands.SpriteSections[command.Index] );
				break;
			case RenderOp.RenderLayers:
				ExecuteLayers( commands, commands.LayerSections[command.Index] );
				break;
			case RenderOp.FillLayers:
				FillLayers( command.Index != 0, command.Start, command.Count );
				break;
		}
	}

	private void PrerenderLayer( int layer, int width, int height )
	{
		if ( width == 0 || height == 0 )
			return;

		RenderAttributes attributes = _csLayerPre.Attributes;
		attributes.Set( "VramBG", _vramBG );
		attributes.Set( "PalBG", _palBG );
		attributes.Set( "BGConfig", _layerConfig );
		attributes.Set( "OutputLayer", _bgLayer[layer] );
		attributes.Set( "VRAMMask", (BGVRAM.Length / 1024) - 1 );
		attributes.Set( "CurBG", layer );
		_csLayerPre.Dispatch( width, height, 1 );
	}

	private void PrerenderSprites( int numSprites )
	{
		int rows = (numSprites + SpritesPerRow - 1) / SpritesPerRow;
		int columns = Math.Min( numSprites, SpritesPerRow );

		RenderAttributes attributes = _csSpritePre.Attributes;
		attributes.Set( "VramOBJ", _vramOBJ );
		attributes.Set( "PalOBJ", _palOBJ );
		attributes.Set( "OAMConfig", _spriteConfig );
		attributes.Set( "OutputAtlas", _spriteTex );
		attributes.Set( "VRAMMask", (OBJVRAM.Length / 1024) - 1 );
		attributes.Set( "NumSprites", numSprites );
		_csSpritePre.Dispatch( columns * SpriteCellSize, rows * SpriteCellSize, 1 );
	}

	private void ExecuteSprites( RenderCommandBuffer commands, in SpriteSection section )
	{
		int lines = section.YEnd - section.YStart;
		_mosaicLine.SetData( commands.Ints.Slice( section.MosaicLines, lines ), section.YStart );

		RenderAttributes attributes = _csSprite.Attributes;
		attributes.Set( "SpriteTex", _spriteTex );
		attributes.Set( "Capture256Tex", Parent.CaptureOutput256Tex );
		attributes.Set( "OAMConfig", _spriteConfig );
		attributes.Set( "Rotscale", _rotscale );
		attributes.Set( "MosaicLine", _mosaicLine );
		attributes.Set( "OBJColor", _objColor );
		attributes.Set( "OBJFlags", _objFlags );
		attributes.Set( "uScaleFactor", Scale );
		attributes.Set( "uYStart", section.YStart );
		attributes.Set( "uYEnd", section.YEnd );
		attributes.Set( "uNumSprites", section.NumSprites );
		attributes.Set( "uWindowEnable", section.Window ? 1 : 0 );
		attributes.Set( "uUseMosaic", section.Mosaic ? 1 : 0 );
		_csSprite.Dispatch( ScreenWidth * Scale, lines * Scale, 1 );
	}

	private void SetOutput( RenderAttributes attributes, int ystart, int yend )
	{
		attributes.Set( "BGLayer1", _bgLayer[1] );
		attributes.Set( "BGLayer2", _bgLayer[2] );
		attributes.Set( "BGLayer3", _bgLayer[3] );
		attributes.Set( "OBJColor", _objColor );
		attributes.Set( "OBJFlags", _objFlags );
		attributes.Set( "Capture128Tex", Parent.CaptureOutput128Tex );
		attributes.Set( "Capture256Tex", Parent.CaptureOutput256Tex );
		attributes.Set( "Scanlines", _scanlines );
		attributes.Set( "BGConfig", _layerConfig );
		attributes.Set( "MosaicTable", _mosaicTable );
		attributes.Set( "OutputTex", OutputTexture );
		attributes.Set( "uScaleFactor", Scale );
		attributes.Set( "uYStart", ystart );
		attributes.Set( "uYEnd", yend );
	}

	private void ExecuteLayers( RenderCommandBuffer commands, in LayerSection section )
	{
		int lines = section.YEnd - section.YStart;
		_scanlines.SetData( commands.Scanlines.Slice( section.Scanlines, lines ), section.YStart );

		sCompositorConfig config = section.Compositor;
		RenderAttributes attributes = _csCompositor.Attributes;
		SetOutput( attributes, section.YStart, section.YEnd );
		attributes.Set( "BGLayer0", config.Enable3D != 0 ? Parent.OutputTex3D : _bgLayer[0] );
		attributes.Set( "uFill", 0 );
		attributes.Set( "uBGPrio0", config.BGPrio0 );
		attributes.Set( "uBGPrio1", config.BGPrio1 );
		attributes.Set( "uBGPrio2", config.BGPrio2 );
		attributes.Set( "uBGPrio3", config.BGPrio3 );
		attributes.Set( "uEnableOBJ", config.EnableOBJ );
		attributes.Set( "uEnable3D", config.Enable3D );
		attributes.Set( "uBlendCnt", config.BlendCnt );
		attributes.Set( "uBlendEffect", config.BlendEffect );
		attributes.Set( "uBlendCoef0", config.BlendCoef0 );
		attributes.Set( "uBlendCoef1", config.BlendCoef1 );
		attributes.Set( "uBlendCoef2", config.BlendCoef2 );
		_csCompositor.Dispatch( ScreenWidth * Scale, lines * Scale, 1 );
	}

	private void FillLayers( bool white, int ystart, int lines )
	{
		RenderAttributes attributes = _csCompositor.Attributes;
		SetOutput( attributes, ystart, ystart + lines );
		attributes.Set( "BGLayer0", _bgLayer[0] );
		attributes.Set( "uFill", white ? 2 : 1 );
		_csCompositor.Dispatch( ScreenWidth * Scale, lines * Scale, 1 );
	}
}
