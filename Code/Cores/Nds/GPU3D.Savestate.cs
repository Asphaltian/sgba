namespace Emulotl.Nds;

public sealed partial class GPU3D
{
	public void DoSavestate( Savestate file )
	{
		file.Section( "GP3D" );

		CmdFIFO.DoSavestate( file, DoSavestateCommand );
		CmdPIPE.DoSavestate( file, DoSavestateCommand );

		file.Var( ref NumCommands );
		file.Var( ref CurCommand );
		file.Var( ref ParamCount );
		file.Var( ref TotalParams );

		file.Var( ref NumPushPopCommands );
		file.Var( ref NumTestCommands );

		file.Var( ref DispCnt );
		file.Var( ref AlphaRefVal );
		file.Var( ref AlphaRef );

		file.VarArray( ToonTable );
		file.VarArray( EdgeTable );

		file.Var( ref FogColor );
		file.Var( ref FogOffset );
		file.VarArray( FogDensityTable );

		file.Var( ref ClearAttr1 );
		file.Var( ref ClearAttr2 );

		file.Var( ref RenderDispCnt );
		file.Var( ref RenderAlphaRef );
		file.VarArray( RenderToonTable );
		file.VarArray( RenderEdgeTable );
		file.Var( ref RenderFogColor );
		file.Var( ref RenderFogOffset );
		file.Var( ref RenderFogShift );
		file.VarArray( RenderFogDensityTable );
		file.Var( ref RenderClearAttr1 );
		file.Var( ref RenderClearAttr2 );
		file.Var( ref RenderXPos );

		file.Var( ref ZeroDotWLimit );
		file.Var( ref GXStat );

		file.VarArray( ExecParams );
		file.Var( ref ExecParamCount );
		file.Var( ref CycleCount );
		file.Var( ref Timestamp );

		DoSavestateMatrices( file );

		file.VarArray( Viewport );
		file.VarArray( PosTestResult );
		file.VarArray( VecTestResult );

		file.Var( ref VertexNum );
		file.Var( ref VertexNumInPoly );
		file.Var( ref NumConsecutivePolygons );
		foreach ( ref Vertex vertex in TempVertexBuffer.AsSpan() )
			vertex.DoSavestate( file );

		file.Var( ref LastStripPolygon );
		file.Var( ref CurRAMBank );
		file.Var( ref NumVertices );
		file.Var( ref NumPolygons );
		file.Var( ref NumOpaquePolygons );
		file.Var( ref FlushRequest );
		file.Var( ref FlushAttributes );

		foreach ( ref Vertex vertex in VertexRAM.AsSpan() )
			vertex.DoSavestate( file );

		foreach ( Polygon polygon in PolygonRAM )
			DoSavestatePolygon( file, polygon );

		CmdStallQueue.DoSavestate( file, DoSavestateCommand );

		file.Var( ref VertexPipeline );
		file.Var( ref NormalPipeline );
		file.Var( ref PolygonPipeline );
		file.Var( ref VertexSlotCounter );
		file.Var( ref VertexSlotsFree );

		DoSavestateRenderList( file );
		DoSavestateVertexState( file );

		if ( file.Saving )
			return;

		ClipMatrixDirty = true;
		UpdateClipMatrix();

		CurVertexBase = CurRAMBank != 0 ? VertexRAM.Length / 2 : 0;
		CurPolygonBase = CurRAMBank != 0 ? PolygonRAM.Length / 2 : 0;

		RenderFrameIdentical = false;
	}

	private void DoSavestateMatrices( Savestate file )
	{
		file.Var( ref MatrixMode );

		file.VarArray( ProjMatrix );
		file.VarArray( PosMatrix );
		file.VarArray( VecMatrix );
		file.VarArray( TexMatrix );

		file.VarArray( ProjMatrixStack );
		file.VarArray( PosMatrixStack );
		file.VarArray( VecMatrixStack );
		file.VarArray( TexMatrixStack );

		file.Var( ref ProjMatrixStackPointer );
		file.Var( ref PosMatrixStackPointer );
		file.Var( ref TexMatrixStackPointer );
	}

	private void DoSavestatePolygon( Savestate file, Polygon polygon )
	{
		file.VarArray( polygon.Vertices );
		file.Var( ref polygon.NumVertices );

		file.VarArray( polygon.FinalZ );
		file.VarArray( polygon.FinalW );
		file.Var( ref polygon.WBuffer );

		file.Var( ref polygon.Attr );
		file.Var( ref polygon.TexParam );
		file.Var( ref polygon.TexPalette );

		file.Var( ref polygon.Degenerate );
		file.Var( ref polygon.FacingView );
		file.Var( ref polygon.Translucent );
		file.Var( ref polygon.IsShadowMask );
		file.Var( ref polygon.IsShadow );
		file.Var( ref polygon.Type );

		file.Var( ref polygon.VTop );
		file.Var( ref polygon.VBottom );
		file.Var( ref polygon.YTop );
		file.Var( ref polygon.YBottom );
		file.Var( ref polygon.XTop );
		file.Var( ref polygon.XBottom );

		file.Var( ref polygon.SortKey );
	}

	private void DoSavestateRenderList( Savestate file )
	{
		file.Var( ref RenderNumPolygons );
		for ( int i = 0; i < RenderPolygonRAM.Length; i++ )
		{
			int index = i < RenderNumPolygons && file.Saving ? Array.IndexOf( PolygonRAM, RenderPolygonRAM[i] ) : -1;
			file.Var( ref index );
			if ( !file.Saving )
				RenderPolygonRAM[i] = index < 0 ? null : PolygonRAM[index];
		}
	}

	private void DoSavestateVertexState( Savestate file )
	{
		file.VarArray( CurVertex );
		file.VarArray( VertexColor );
		file.VarArray( TexCoords );
		file.VarArray( RawTexCoords );
		file.VarArray( Normal );

		file.VarArray( LightDirection );
		file.VarArray( SpecRecip );
		file.VarArray( LightColor );
		file.VarArray( MatDiffuse );
		file.VarArray( MatAmbient );
		file.VarArray( MatSpecular );
		file.VarArray( MatEmission );

		file.Var( ref UseShininessTable );
		file.VarArray( ShininessTable );

		file.Var( ref AbortFrame );
		file.Var( ref GeometryEnabled );
		file.Var( ref RenderingEnabled );
		file.Var( ref PolygonMode );
		file.Var( ref PolygonAttr );
		file.Var( ref CurPolygonAttr );
		file.Var( ref TexParam );
		file.Var( ref TexPalette );
	}

	private static void DoSavestateCommand( Savestate file, ref CmdFIFOEntry entry )
	{
		file.Var( ref entry.Command );
		file.Var( ref entry.Param );
	}
}
