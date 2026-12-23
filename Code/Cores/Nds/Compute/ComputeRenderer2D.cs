namespace Emulotl.Nds;

public sealed partial class ComputeRenderer2D
{
	private const int ScreenWidth = ComputeRenderer.ScreenWidth;
	private const int ScreenHeight = ComputeRenderer.ScreenHeight;
	private const uint Unmapped = 0xFFFFFFFF;
	private const int BGPaletteRows = 1 + (4 * 16);
	private const int OBJPaletteRows = 1 + 16;

	private readonly GPU2D GPU2D;
	private readonly GPU GPU;
	private readonly GPU3D GPU3D;
	private readonly ComputeRenderer Parent;
	private readonly int Num;

	private readonly sBGConfig[] LayerConfig = new sBGConfig[4];
	private readonly Vec4i[] Rotscale = new Vec4i[32];
	private readonly sOAM[] SpriteConfig = new sOAM[128];
	private readonly sScanline[] ScanlineConfig = new sScanline[ScreenHeight];
	private readonly int[] MosaicLine = new int[ScreenHeight];
	private readonly uint[,] BGVRAMRange = new uint[4, 4];
	private readonly VRAMBitField BGDirty = new( 1024 );

	private int LastLine;
	private bool UnitEnabled;
	private uint DispCnt;
	private byte LayerEnable;
	private byte ForcedBlank;
	private readonly ushort[] BGCnt = new ushort[4];
	private ushort BlendCnt;
	private byte EVA, EVB, EVY;
	private bool LayerConfigDirty;

	private int LastSpriteLine;
	private readonly byte[] OAM = new byte[0x400];
	private int NumSprites;
	private bool SpriteUseMosaic;
	private uint SpriteDispCnt;
	private bool SpriteConfigDirty;
	private bool SpriteDirty;

	public ComputeRenderer2D( GPU2D gpu2d, GPU gpu, GPU3D gpu3d, ComputeRenderer parent )
	{
		GPU2D = gpu2d;
		GPU = gpu;
		GPU3D = gpu3d;
		Parent = parent;
		Num = (int)gpu2d.Num;
	}

	private RenderCommandBuffer Commands => Parent.Commands;

	private byte[] BGVRAM => Num == 0 ? GPU.VRAMFlat_ABG : GPU.VRAMFlat_BBG;
	private byte[] OBJVRAM => Num == 0 ? GPU.VRAMFlat_AOBJ : GPU.VRAMFlat_BOBJ;

	public void Reset()
	{
		Array.Clear( LayerConfig );
		Array.Clear( Rotscale );
		Array.Clear( SpriteConfig );
		Array.Clear( ScanlineConfig );
		Array.Clear( MosaicLine );

		LastLine = 0;

		UnitEnabled = false;

		DispCnt = 0;
		LayerEnable = 0;
		ForcedBlank = 0;
		Array.Clear( BGCnt );
		BlendCnt = 0;
		EVA = 0;
		EVB = 0;
		EVY = 0;

		for ( int layer = 0; layer < 4; layer++ )
			SetVRAMRange( layer, Unmapped, Unmapped, Unmapped, Unmapped );

		LayerConfigDirty = true;

		LastSpriteLine = 0;
		Array.Clear( OAM );
		NumSprites = 0;
		SpriteUseMosaic = false;

		SpriteDispCnt = 0;
		SpriteConfigDirty = true;
		SpriteDirty = true;
	}

	public void MarkCaptureAllocated()
	{
		LayerConfigDirty = true;
		SpriteConfigDirty = true;
	}

	private void SetVRAMRange( int layer, uint tileStart, uint tileSize, uint mapStart, uint mapSize )
	{
		BGVRAMRange[layer, 0] = tileStart;
		BGVRAMRange[layer, 1] = tileSize;
		BGVRAMRange[layer, 2] = mapStart;
		BGVRAMRange[layer, 3] = mapSize;
	}

	private bool IsScreenOn()
	{
		if ( !GPU.ScreensEnabled ) return false;
		if ( !GPU2D.Enabled ) return false;
		if ( GPU2D.ForcedBlank != 0 ) return false;

		int masterbright = Num != 0 ? GPU.MasterBrightnessB : GPU.MasterBrightnessA;
		int brightmode = masterbright >> 14;
		int brightness = masterbright & 0x1F;
		if ( brightmode is 1 or 2 && brightness >= 16 )
			return false;

		int layers = GPU2D.LayerEnable | 0x20;
		int bldeffect = (GPU2D.BlendCnt >> 6) & 0x3;
		int bldlayers = GPU2D.BlendCnt & layers & 0x3F;
		if ( bldeffect is 2 or 3 && bldlayers == layers && GPU2D.EVY >= 16 && (GPU2D.DispCnt & 0xE000) == 0 )
			return false;

		uint dispmode = (GPU2D.DispCnt >> 16) & 0x3;
		if ( dispmode != 1 )
		{
			if ( Num != 0 ) return false;
			if ( !GPU.CaptureEnable ) return false;
		}

		return true;
	}

	public void DrawScanline( int line )
	{
		uint palmask = 1u << (Num * 2);

		uint dispcntDiff = GPU2D.DispCnt ^ DispCnt;
		int layerDiff = GPU2D.LayerEnable ^ LayerEnable;

		int layerPreDirty = 0;
		bool screenOn = IsScreenOn();

		if ( (dispcntDiff & 0x8) != 0 )
			layerPreDirty |= 0x1;
		if ( (dispcntDiff & 0x7) != 0 )
			layerPreDirty |= 0xC;
		if ( (dispcntDiff & 0x7F000000) != 0 )
			layerPreDirty |= 0xF;

		bool compDirty = (dispcntDiff & 0x0000E008) != 0
			|| (layerDiff & 0x1F) != 0
			|| UnitEnabled != GPU2D.Enabled
			|| ForcedBlank != GPU2D.ForcedBlank;

		for ( int layer = 0; layer < 4; layer++ )
		{
			int diff = GPU2D.BGCnt[layer] ^ BGCnt[layer];
			int mask = layer < 2 ? 0xFFBC : 0xDFBC;
			if ( (diff & mask) != 0 )
				layerPreDirty |= 1 << layer;
			if ( (diff & ~mask) != 0 )
				compDirty = true;
		}

		if ( GPU2D.BlendCnt != BlendCnt || GPU2D.EVA != EVA || GPU2D.EVB != EVB || GPU2D.EVY != EVY )
			compDirty = true;

		VRAMBitField bgExtPalDirty = Num == 0 ? GPU.VRAMDirty_ABGExtPal.Dirty : GPU.VRAMDirty_BBGExtPal.Dirty;
		BGDirty.Clear();
		bgExtPalDirty.Clear();

		if ( screenOn )
			UpdateBGVRAM();

		for ( int layer = 0; layer < 4; layer++ )
		{
			if ( IsVRAMRangeDirty( layer ) )
				layerPreDirty |= 1 << layer;

			ref sBGConfig cfg = ref LayerConfig[layer];
			if ( cfg.Type is 1 or 3 && cfg.PalOffset > 0 )
			{
				if ( bgExtPalDirty.CheckRange( (uint)(cfg.PalOffset - 1), 16 ) )
					layerPreDirty |= 1 << layer;
			}
			else if ( cfg.Type <= 4 )
			{
				if ( (GPU.PaletteDirty & palmask) != 0 )
					layerPreDirty |= 1 << layer;
			}
		}

		if ( layerPreDirty != 0 || Parent.NeedPartialRender )
			compDirty = true;

		if ( (compDirty || SpriteDirty) && line > 0 )
			DoRenderSprites( line );

		if ( compDirty && line > 0 )
		{
			RenderScreen( LastLine, line );
			LastLine = line;
		}

		UnitEnabled = GPU2D.Enabled;
		DispCnt = GPU2D.DispCnt;
		LayerEnable = GPU2D.LayerEnable;
		ForcedBlank = GPU2D.ForcedBlank;
		Array.Copy( GPU2D.BGCnt, BGCnt, 4 );
		BlendCnt = GPU2D.BlendCnt;
		EVA = GPU2D.EVA;
		EVB = GPU2D.EVB;
		EVY = GPU2D.EVY;

		if ( layerPreDirty != 0 || LayerConfigDirty )
			UpdateLayerConfig();

		UpdateScanlineConfig( line );

		UploadVRAM( RenderOp.UploadVramBG, BGVRAM, BGDirty );

		if ( (GPU.PaletteDirty & palmask) != 0 || bgExtPalDirty.CheckRange( 0, 64 ) )
			UploadBGPalette();

		GPU.PaletteDirty &= ~palmask;

		for ( int layer = 0; layer < 4; layer++ )
		{
			if ( (layerPreDirty & (1 << layer)) != 0 && LayerConfig[layer].Type < 6 )
				Commands.Record( RenderOp.PrerenderLayer, Num, layer, start: LayerConfig[layer].SizeX, count: LayerConfig[layer].SizeY );
		}

		if ( SpriteDirty )
		{
			NumSprites = 0;
			SpriteUseMosaic = false;
			UpdateOAM( 0, ScreenHeight );

			UploadOBJPalette();

			if ( HasPrerenderedSprites() )
				Commands.Record( RenderOp.PrerenderSprites, Num, count: NumSprites );

			LastSpriteLine = line;
		}

		LayerConfigDirty = false;
		SpriteDirty = false;
	}

	private void UpdateBGVRAM()
	{
		if ( Num == 0 )
		{
			VRAMBitField dirty = GPU.VRAMDirty_ABG.DeriveState( GPU.VRAMMap_ABG, GPU );
			GPU.MakeVRAMFlat_ABGCoherent( dirty );
			Array.Copy( dirty.Data, BGDirty.Data, dirty.Data.Length );

			GPU.MakeVRAMFlat_ABGExtPalCoherent( GPU.VRAMDirty_ABGExtPal.DeriveState( GPU.VRAMMap_ABGExtPal, GPU ) );
			GPU.MakeVRAMFlat_AOBJExtPalCoherent( GPU.VRAMDirty_AOBJExtPal.DeriveState( GPU.VRAMMap_AOBJExtPal, GPU ) );
		}
		else
		{
			VRAMBitField dirty = GPU.VRAMDirty_BBG.DeriveState( GPU.VRAMMap_BBG, GPU );
			GPU.MakeVRAMFlat_BBGCoherent( dirty );
			for ( int i = 0; i < BGDirty.Data.Length; i += dirty.Data.Length )
				Array.Copy( dirty.Data, 0, BGDirty.Data, i, dirty.Data.Length );

			GPU.MakeVRAMFlat_BBGExtPalCoherent( GPU.VRAMDirty_BBGExtPal.DeriveState( GPU.VRAMMap_BBGExtPal, GPU ) );
			GPU.MakeVRAMFlat_BOBJExtPalCoherent( GPU.VRAMDirty_BOBJExtPal.DeriveState( GPU.VRAMMap_BOBJExtPal, GPU ) );
		}
	}

	private bool IsVRAMRangeDirty( int layer )
	{
		for ( int r = 0; r < 4; r += 2 )
		{
			if ( BGVRAMRange[layer, r] == Unmapped )
				continue;

			uint start = (BGVRAMRange[layer, r] >> 9) & 0x3FF;
			uint count = BGVRAMRange[layer, r + 1] >> 9;
			if ( start + count > 1024 )
			{
				if ( BGDirty.CheckRange( start, 1024 - start ) || BGDirty.CheckRange( 0, count - (1024 - start) ) )
					return true;
			}
			else if ( BGDirty.CheckRange( start, count ) )
			{
				return true;
			}
		}

		return false;
	}

	private bool UploadVRAM( RenderOp op, byte[] vram, VRAMBitField dirty )
	{
		const int BytesPerEntry = 64 * GPU.VRAMDirtyGranularity;

		bool uploaded = false;
		int entries = vram.Length / BytesPerEntry;
		for ( int i = 0; i < entries; )
		{
			if ( dirty.Data[i] == 0 )
			{
				i++;
				continue;
			}

			int first = i;
			while ( i < entries && dirty.Data[i] != 0 )
				i++;

			int offset = first * BytesPerEntry;
			int bytes = (i - first) * BytesPerEntry;
			Commands.Record( op, Num, offset: offset / 4, start: Commands.AddWords( vram, offset, bytes ), count: bytes / 4 );
			uploaded = true;
		}

		return uploaded;
	}

	private void UploadBGPalette()
	{
		byte[] extPal = Num == 0 ? GPU.VRAMFlat_ABGExtPal : GPU.VRAMFlat_BBGExtPal;
		int start = Commands.AddWords( GPU.Palette, Num == 0 ? 0 : 0x400, 512 );
		Commands.AddWords( extPal, 0, (BGPaletteRows - 1) * 512 );
		Commands.Record( RenderOp.UploadPalBG, Num, start: start, count: BGPaletteRows * 128 );
	}

	private void UploadOBJPalette()
	{
		byte[] extPal = Num == 0 ? GPU.VRAMFlat_AOBJExtPal : GPU.VRAMFlat_BOBJExtPal;
		int start = Commands.AddWords( GPU.Palette, Num == 0 ? 0x200 : 0x600, 512 );
		Commands.AddWords( extPal, 0, (OBJPaletteRows - 1) * 512 );
		Commands.Record( RenderOp.UploadPalOBJ, Num, start: start, count: OBJPaletteRows * 128 );
	}

	private bool HasPrerenderedSprites()
	{
		for ( int i = 0; i < NumSprites; i++ )
		{
			if ( SpriteConfig[i].Type < 3 )
				return true;
		}

		return false;
	}

	public void DrawSprites( int line )
	{
		uint oammask = 1u << Num;
		bool dirty = false;

		MosaicLine[line] = (int)GPU2D.OBJMosaicLine;

		uint dispcntDiff = GPU2D.DispCnt ^ SpriteDispCnt;
		SpriteDispCnt = GPU2D.DispCnt;
		if ( (dispcntDiff & 0x80F000F0) != 0 )
			dirty = true;

		if ( IsScreenOn() )
		{
			VRAMBitField objDirty;
			if ( Num == 0 )
			{
				objDirty = GPU.VRAMDirty_AOBJ.DeriveState( GPU.VRAMMap_AOBJ, GPU );
				GPU.MakeVRAMFlat_AOBJCoherent( objDirty );
			}
			else
			{
				objDirty = GPU.VRAMDirty_BOBJ.DeriveState( GPU.VRAMMap_BOBJ, GPU );
				GPU.MakeVRAMFlat_BOBJCoherent( objDirty );
			}

			if ( UploadVRAM( RenderOp.UploadVramOBJ, OBJVRAM, objDirty ) )
				dirty = true;
		}

		if ( (GPU.OAMDirty & oammask) != 0 || SpriteConfigDirty )
		{
			Array.Copy( GPU.OAM, Num == 0 ? 0 : 0x400, OAM, 0, 0x400 );
			GPU.OAMDirty &= ~oammask;
			SpriteConfigDirty = false;
			dirty = true;
		}

		if ( dirty )
			SpriteDirty = true;
	}

	public void VBlank()
	{
		DoRenderSprites( ScreenHeight );
		RenderScreen( LastLine, ScreenHeight );

		LastSpriteLine = 0;
		LastLine = 0;
	}

	private void DoRenderSprites( int line )
	{
		if ( LastSpriteLine >= line )
			return;

		SpriteSection section = new()
		{
			YStart = LastSpriteLine,
			YEnd = line,
			NumSprites = NumSprites,
			Window = (GPU2D.DispCnt & (1 << 15)) != 0,
			Mosaic = SpriteUseMosaic,
			MosaicLines = Commands.Ints.Add( MosaicLine, LastSpriteLine, line - LastSpriteLine )
		};

		Commands.Record( RenderOp.RenderSprites, Num, Commands.SpriteSections.Add( section ) );
	}

	private void RenderScreen( int ystart, int yend )
	{
		if ( ForcedBlank != 0 || !UnitEnabled )
		{
			bool white = UnitEnabled || Num != 0;
			Commands.Record( RenderOp.FillLayers, Num, white ? 1 : 0, start: ystart, count: yend - ystart );
			return;
		}

		LayerSection section = new()
		{
			YStart = ystart,
			YEnd = yend,
			Scanlines = Commands.Scanlines.Add( ScanlineConfig, ystart, yend - ystart ),
			Compositor = GetCompositorConfig()
		};

		Commands.Record( RenderOp.RenderLayers, Num, Commands.LayerSections.Add( section ) );
	}
}
