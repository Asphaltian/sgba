namespace Emulotl.Nds;

public sealed partial class ComputeRenderer3D
{
	public void RenderFrame()
	{
		if ( !Texcache.Update( out int clearBitmapDirty ) && GPU3D.RenderFrameIdentical )
			return;

		GPU.GetCaptureInfo_Texture( _captureInfo );

		ClearBitmapDirty |= clearBitmapDirty;
		if ( (GPU3D.RenderDispCnt & (1 << 14)) != 0 )
			UpdateClearBitmap();

		BuildSpanSetups();
		FillMeta();

		int numPolygons = (int)GPU3D.RenderNumPolygons;
		int numSetupIndices = Math.Min( _ySpanIndices.Count, _maxYSpanIndices );
		Frame3D frame = new()
		{
			Meta = Commands.Words.Add( _meta, 0, _meta.Length ),
			Polygons = Commands.Polygons.Add( _renderPolygons, 0, numPolygons ),
			NumPolygons = numPolygons,
			YSpans = Commands.YSpans.Add( _ySpanSetups, 0, _numYSpans ),
			NumYSpans = _numYSpans,
			SetupIndices = Commands.SetupIndices.Allocate( numSetupIndices ),
			NumSetupIndices = numSetupIndices,
			Variants = Commands.Variants.Add( _variants, 0, _numVariants ),
			NumVariants = _numVariants,
			WBuffer = _numYSpans > 0 && GPU3D.RenderPolygonRAM[0].WBuffer,
			DispCnt = GPU3D.RenderDispCnt
		};
		_ySpanIndices.CopyTo( 0, Commands.SetupIndices.Items, frame.SetupIndices, numSetupIndices );

		Commands.Record( RenderOp.Render3D, index: Commands.Frames3D.Add( frame ) );
	}

	private void UpdateClearBitmap()
	{
		if ( (ClearBitmapDirty & (1 << 0)) != 0 )
		{
			int start = Commands.Words.Allocate( ClearBitmapSize );
			for ( int i = 0; i < ClearBitmapSize; i++ )
			{
				ushort color = BitConverter.ToUInt16( GPU.VRAMFlat_Texture, 0x40000 + (i * 2) );
				Commands.Words[start + i] = TextureCache.ConvertRGB5ToRGB6( color ) | ((color & 0x8000) != 0 ? 0x1F000000u : 0);
			}
			Commands.Record( RenderOp.UploadClearBitmap, index: 0, start: start );
		}

		if ( (ClearBitmapDirty & (1 << 1)) != 0 )
		{
			int start = Commands.Words.Allocate( ClearBitmapSize );
			for ( int i = 0; i < ClearBitmapSize; i++ )
			{
				uint val = BitConverter.ToUInt16( GPU.VRAMFlat_Texture, 0x60000 + (i * 2) );
				uint depth = ((val & 0x7FFF) * 0x200) + 0x1FF;
				uint fog = (val & 0x8000) << 9;
				Commands.Words[start + i] = depth | fog;
			}
			Commands.Record( RenderOp.UploadClearBitmap, index: 1, start: start );
		}

		ClearBitmapDirty = 0;
	}

	private void FillMeta()
	{
		_meta[0] = GPU3D.RenderNumPolygons;
		_meta[1] = (uint)_numVariants;
		_meta[2] = GPU3D.RenderAlphaRef;
		_meta[3] = GPU3D.RenderDispCnt;

		uint cr = (GPU3D.RenderClearAttr1 << 1) & 0x3E; if ( cr != 0 ) cr++;
		uint cg = (GPU3D.RenderClearAttr1 >> 4) & 0x3E; if ( cg != 0 ) cg++;
		uint cb = (GPU3D.RenderClearAttr1 >> 9) & 0x3E; if ( cb != 0 ) cb++;
		uint ca = (GPU3D.RenderClearAttr1 >> 16) & 0x1F;
		_meta[140] = cr | (cg << 8) | (cb << 16) | (ca << 24);
		_meta[141] = ((GPU3D.RenderClearAttr2 & 0x7FFF) * 0x200) + 0x1FF;
		_meta[142] = GPU3D.RenderClearAttr1 & 0x3F008000;

		uint xoff = (GPU3D.RenderClearAttr2 >> 16) & 0xFF;
		uint yoff = (GPU3D.RenderClearAttr2 >> 24) & 0xFF;
		_meta[146] = BitConverter.SingleToUInt32Bits( xoff / 256.0f );
		_meta[147] = BitConverter.SingleToUInt32Bits( yoff / 256.0f );

		for ( int i = 0; i < 32; i++ )
		{
			uint color = GPU3D.RenderToonTable[i];
			uint r = (color << 1) & 0x3E;
			uint g = (color >> 4) & 0x3E;
			uint b = (color >> 9) & 0x3E;
			if ( r != 0 ) r++;
			if ( g != 0 ) g++;
			if ( b != 0 ) b++;
			_meta[4 + i * 4 + 0] = r | (g << 8) | (b << 16);
		}
		for ( int i = 0; i < 34; i++ )
			_meta[4 + i * 4 + 1] = GPU3D.RenderFogDensityTable[i];
		for ( int i = 0; i < 8; i++ )
		{
			uint color = GPU3D.RenderEdgeTable[i];
			uint r = (color << 1) & 0x3E;
			uint g = (color >> 4) & 0x3E;
			uint b = (color >> 9) & 0x3E;
			if ( r != 0 ) r++;
			if ( g != 0 ) g++;
			if ( b != 0 ) b++;
			_meta[4 + i * 4 + 2] = r | (g << 8) | (b << 16);
		}

		_meta[143] = GPU3D.RenderFogOffset;
		_meta[144] = GPU3D.RenderFogShift;
		uint fr = (GPU3D.RenderFogColor << 1) & 0x3E; if ( fr != 0 ) fr++;
		uint fg = (GPU3D.RenderFogColor >> 4) & 0x3E; if ( fg != 0 ) fg++;
		uint fb = (GPU3D.RenderFogColor >> 9) & 0x3E; if ( fb != 0 ) fb++;
		uint fa = (GPU3D.RenderFogColor >> 16) & 0x1F;
		_meta[145] = fr | (fg << 8) | (fb << 16) | (fa << 24);
	}

	private void BuildSpanSetups()
	{
		_numYSpans = 0;
		_ySpanIndices.Clear();
		ResetVariants();

		bool enableTextureMaps = (GPU3D.RenderDispCnt & (1 << 0)) != 0;

		for ( int i = 0; i < GPU3D.RenderNumPolygons; i++ )
		{
			Polygon polygon = GPU3D.RenderPolygonRAM[i];

			int nverts = (int)polygon.NumVertices;
			uint vtop = polygon.VTop;

			uint curVL = vtop, curVR = vtop;
			uint nextVL, nextVR;

			_renderPolygons[i].FirstXSpan = (uint)_ySpanIndices.Count;
			_renderPolygons[i].Attr = polygon.Attr;
			AssignVariant( i, enableTextureMaps );

			if ( polygon.FacingView )
			{
				nextVL = curVL + 1;
				if ( nextVL >= nverts ) nextVL = 0;
				nextVR = curVR - 1;
				if ( (int)nextVR < 0 ) nextVR = (uint)(nverts - 1);
			}
			else
			{
				nextVL = curVL - 1;
				if ( (int)nextVL < 0 ) nextVL = (uint)(nverts - 1);
				nextVR = curVR + 1;
				if ( nextVR >= nverts ) nextVR = 0;
			}

			int ytop = _screenHeight, ybot = 0;
			for ( int v = 0; v < nverts; v++ )
			{
				ref Vertex vtx = ref GPU3D.VertexRAM[polygon.Vertices[v]];
				_scaledPositions[v, 0] = (vtx.Hx * Scale) >> 4;
				_scaledPositions[v, 1] = (vtx.Hy * Scale) >> 4;
				ytop = Math.Min( _scaledPositions[v, 1], ytop );
				ybot = Math.Max( _scaledPositions[v, 1], ybot );
			}
			_renderPolygons[i].YTop = ytop;
			_renderPolygons[i].YBot = ybot;
			_renderPolygons[i].XMin = _screenWidth;
			_renderPolygons[i].XMax = 0;

			if ( ybot == ytop )
			{
				int dtop = 0, dbot = 0;

				_renderPolygons[i].YBot++;

				int j = 1;
				if ( _scaledPositions[j, 0] < _scaledPositions[dtop, 0] ) dtop = j;
				if ( _scaledPositions[j, 0] > _scaledPositions[dbot, 0] ) dbot = j;

				j = nverts - 1;
				if ( _scaledPositions[j, 0] < _scaledPositions[dtop, 0] ) dtop = j;
				if ( _scaledPositions[j, 0] > _scaledPositions[dbot, 0] ) dbot = j;

				int curSpanL = _numYSpans;
				SetupYSpanDummy( ref _renderPolygons[i], ref _ySpanSetups[_numYSpans++], polygon, dtop, 0, _scaledPositions );
				int curSpanR = _numYSpans;
				SetupYSpanDummy( ref _renderPolygons[i], ref _ySpanSetups[_numYSpans++], polygon, dbot, 1, _scaledPositions );

				_ySpanIndices.Add( new SetupIndices
				{
					PolyIdx = (ushort)i,
					SpanIdxL = (ushort)curSpanL,
					SpanIdxR = (ushort)curSpanR,
					Y = (ushort)ytop
				} );
			}
			else
			{
				int curSpanL = _numYSpans;
				SetupYSpan( ref _renderPolygons[i], ref _ySpanSetups[_numYSpans++], polygon, (int)curVL, (int)nextVL, 0, _scaledPositions );
				int curSpanR = _numYSpans;
				SetupYSpan( ref _renderPolygons[i], ref _ySpanSetups[_numYSpans++], polygon, (int)curVR, (int)nextVR, 1, _scaledPositions );

				for ( int y = ytop; y < ybot; y++ )
				{
					if ( y >= _scaledPositions[nextVL, 1] && curVL != polygon.VBottom )
					{
						while ( y >= _scaledPositions[nextVL, 1] && curVL != polygon.VBottom )
						{
							curVL = nextVL;
							if ( polygon.FacingView )
							{
								nextVL = curVL + 1;
								if ( nextVL >= nverts ) nextVL = 0;
							}
							else
							{
								nextVL = curVL - 1;
								if ( (int)nextVL < 0 ) nextVL = (uint)(nverts - 1);
							}
						}

						curSpanL = _numYSpans;
						SetupYSpan( ref _renderPolygons[i], ref _ySpanSetups[_numYSpans++], polygon, (int)curVL, (int)nextVL, 0, _scaledPositions );
					}
					if ( y >= _scaledPositions[nextVR, 1] && curVR != polygon.VBottom )
					{
						while ( y >= _scaledPositions[nextVR, 1] && curVR != polygon.VBottom )
						{
							curVR = nextVR;
							if ( polygon.FacingView )
							{
								nextVR = curVR - 1;
								if ( (int)nextVR < 0 ) nextVR = (uint)(nverts - 1);
							}
							else
							{
								nextVR = curVR + 1;
								if ( nextVR >= nverts ) nextVR = 0;
							}
						}

						curSpanR = _numYSpans;
						SetupYSpan( ref _renderPolygons[i], ref _ySpanSetups[_numYSpans++], polygon, (int)curVR, (int)nextVR, 1, _scaledPositions );
					}

					_ySpanIndices.Add( new SetupIndices
					{
						PolyIdx = (ushort)i,
						SpanIdxL = (ushort)curSpanL,
						SpanIdxR = (ushort)curSpanR,
						Y = (ushort)y
					} );
					}
			}
		}
	}
}
