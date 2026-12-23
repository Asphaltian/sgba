namespace Emulotl.Nds;

public sealed partial class ComputeRenderer3D
{
	private const int BlendModulate = 0;
	private const int BlendDecal = 1;
	private const int BlendToon = 2;
	private const int BlendHighlight = 3;

	public void Execute( RenderCommandBuffer commands, in RenderCommand command )
	{
		switch ( command.Op )
		{
			case RenderOp.ResetTextures:
				DisposeTextures();
				break;
			case RenderOp.UploadTexture:
				UploadTexture( commands, commands.TextureUploads[command.Index] );
				break;
			case RenderOp.UploadClearBitmap:
				_clearBitmap[command.Index].SetData( commands.Words.Slice( command.Start, ClearBitmapSize ) );
				break;
			case RenderOp.Render3D:
				ExecuteFrame( commands, commands.Frames3D[command.Index] );
				break;
		}
	}

	private void UploadTexture( RenderCommandBuffer commands, in TextureUpload upload )
	{
		int texels = upload.Width * upload.Height;
		if ( !_textures.TryGetValue( upload.Texture, out GpuBuffer<uint> texture ) )
		{
			texture = new GpuBuffer<uint>( texels * upload.Layers );
			_textures.Add( upload.Texture, texture );
		}

		texture.SetData( commands.Words.Slice( upload.Data, texels ), upload.Layer * texels );
	}

	private void ExecuteFrame( RenderCommandBuffer commands, in Frame3D frame )
	{
		_metaBuffer.SetData( commands.Words.Slice( frame.Meta, _meta.Length ) );

		BindCommon();
		_attributes.Set( "D_WBUFFER", frame.WBuffer ? 1 : 0 );

		_csClearCoarseBinMask.DispatchWithAttributes( _attributes, _tilesPerLine * _tileLines, 1, 1 );

		if ( frame.NumYSpans > 0 )
		{
			_renderPolygonBuffer.SetData( commands.Polygons.Slice( frame.Polygons, frame.NumPolygons ) );
			_ySpanSetupBuffer.SetData( commands.YSpans.Slice( frame.YSpans, frame.NumYSpans ) );
			_ySpanIndicesBuffer.SetData( commands.SetupIndices.Slice( frame.SetupIndices, frame.NumSetupIndices ) );

			_csClearIndirectWorkCount.DispatchWithAttributes( _attributes, frame.NumVariants, 1, 1 );
			_csInterpSpans.DispatchWithAttributes( _attributes, frame.NumSetupIndices, 1, 1 );
			_csBinCombined.DispatchWithAttributes( _attributes, frame.NumPolygons, _screenWidth / _coarseTileW, _screenHeight / _coarseTileH );
			_csCalcWorkOffset.DispatchWithAttributes( _attributes, frame.NumVariants, 1, 1 );
			_csSortWork.DispatchIndirectWithAttributes( _attributes, _indirectArgs, SortWorkArgIndex );

			bool highlight = (frame.DispCnt & (1 << 1)) != 0;
			for ( int i = 0; i < frame.NumVariants; i++ )
				Rasterise( i, commands.Variants[frame.Variants + i], highlight );
		}

		_csDepthBlend.DispatchWithAttributes( _attributes, _screenWidth, _screenHeight, 1 );

		_attributes.Set( "D_EDGEMARKING", (int)((frame.DispCnt >> 5) & 1) );
		_attributes.Set( "D_FOG", (int)((frame.DispCnt >> 7) & 1) );
		_attributes.Set( "D_AA", (int)((frame.DispCnt >> 4) & 1) );
		_csFinalPass.DispatchWithAttributes( _attributes, _screenWidth, _screenHeight, 1 );
	}

	private void Rasterise( int index, in RenderVariant variant, bool highlight )
	{
		bool textured = variant.Texture != NoTexture;
		int blend = variant.BlendMode switch
		{
			2 => highlight ? BlendHighlight : BlendToon,
			1 or 3 when textured => BlendDecal,
			_ => BlendModulate
		};

		_attributes.Set( "CurrentTexture", variant.Texture > 0 ? _textures[variant.Texture] : _noTexture );
		_attributes.Set( "D_TEXTURE", textured ? 1 : 0 );
		_attributes.Set( "D_BLEND", blend );
		_attributes.Set( "D_SHADOWMASK", variant.BlendMode == 4 ? 1 : 0 );
		_attributes.Set( "CurVariant", index );
		_attributes.Set( "TexWidth", variant.Width );
		_attributes.Set( "TexHeight", variant.Height );
		_attributes.Set( "TexSampler", variant.Sampler );
		_attributes.Set( "TexIsCapture", variant.Texture == Capture128Texture ? 1 : variant.Texture == Capture256Texture ? 2 : 0 );
		_attributes.Set( "CaptureYOffset", variant.CaptureYOffset );
		_csRaster.DispatchIndirectWithAttributes( _attributes, _indirectArgs, (uint)index );
	}

	private void BindCommon()
	{
		_attributes.Set( "MetaUniform", _metaBuffer );
		_attributes.Set( "RenderPolygons", _renderPolygonBuffer );
		_attributes.Set( "YSpanSetups", _ySpanSetupBuffer );
		_attributes.Set( "YSpanIndices", _ySpanIndicesBuffer );
		_attributes.Set( "XSpanSetups", _xSpanSetupBuffer );
		_attributes.Set( "BinResult", _binResultBuffer );
		_attributes.Set( "WorkDesc", _workDescBuffer );
		_attributes.Set( "IndirectArgs", _indirectArgs );
		_attributes.Set( "TileColor", _tileMemory[0] );
		_attributes.Set( "TileDepth", _tileMemory[1] );
		_attributes.Set( "TileAttr", _tileMemory[2] );
		_attributes.Set( "FinalTile", _finalTileBuffer );
		_attributes.Set( "ClearBitmapColor", _clearBitmap[0] );
		_attributes.Set( "ClearBitmapDepth", _clearBitmap[1] );
		_attributes.Set( "Capture128Tex", Parent.CaptureOutput128Tex );
		_attributes.Set( "Capture256Tex", Parent.CaptureOutput256Tex );
		_attributes.Set( "OutputTex", OutputTexture );

		_attributes.Set( "uScaleFactor", Scale );
		_attributes.Set( "TileSize", _tileSize );
		_attributes.Set( "TilesPerLine", _tilesPerLine );
		_attributes.Set( "TileLines", _tileLines );
		_attributes.Set( "CoarseTileW", _coarseTileW );
		_attributes.Set( "CoarseTileH", _coarseTileH );
		_attributes.Set( "ScreenWidth", _screenWidth );
		_attributes.Set( "ScreenHeight", _screenHeight );
		_attributes.Set( "MaxWorkTiles", _maxWorkTiles );
	}
}
