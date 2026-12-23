namespace Emulotl.Nds;

public sealed partial class ComputeRenderer2D
{
	private static readonly byte[] SpriteWidthTab =
	[
		8, 16, 8, 8,
		16, 32, 8, 8,
		32, 32, 16, 8,
		64, 64, 32, 8
	];
	private static readonly byte[] SpriteHeightTab =
	[
		8, 8, 16, 8,
		16, 8, 32, 8,
		32, 16, 32, 8,
		64, 32, 64, 8
	];

	private readonly int[] CaptureInfoBG = new int[32];
	private readonly int[] CaptureInfoOBJ = new int[16];
	private readonly int[] LayerType = new int[4];

	private int ReadOAM( int index ) => OAM[index * 2] | (OAM[(index * 2) + 1] << 8);

	private void UpdateScanlineConfig( int line )
	{
		ref sScanline cfg = ref ScanlineConfig[line];

		uint dispcnt = GPU2D.DispCnt;
		uint bgmode = DispCnt & 0x7;
		bool xmosaic = GPU2D.BGMosaicSize[0] > 0;

		if ( (DispCnt & (1 << 3)) != 0 )
		{
			int xpos = GPU3D.RenderXPos & 0x1FF;
			cfg.BGOffsetX0 = xpos - ((xpos & 0x100) << 1);
			cfg.BGOffsetY0 = line;
			cfg.BGMosaicEnable0 = 0;
		}
		else
		{
			cfg.BGOffsetX0 = GPU2D.BGXPos[0];
			if ( (GPU2D.BGCnt[0] & (1 << 6)) != 0 )
			{
				cfg.BGOffsetY0 = (int)(GPU2D.BGYPos[0] + GPU2D.BGMosaicLine);
				cfg.BGMosaicEnable0 = xmosaic ? 1 : 0;
			}
			else
			{
				cfg.BGOffsetY0 = (int)(GPU2D.BGYPos[0] + line);
				cfg.BGMosaicEnable0 = 0;
			}
		}

		cfg.BGOffsetX1 = GPU2D.BGXPos[1];
		if ( (GPU2D.BGCnt[1] & (1 << 6)) != 0 )
		{
			cfg.BGOffsetY1 = (int)(GPU2D.BGYPos[1] + GPU2D.BGMosaicLine);
			cfg.BGMosaicEnable1 = xmosaic ? 1 : 0;
		}
		else
		{
			cfg.BGOffsetY1 = (int)(GPU2D.BGYPos[1] + line);
			cfg.BGMosaicEnable1 = 0;
		}

		if ( (bgmode == 2) || (bgmode >= 4 && bgmode <= 6) )
		{
			cfg.BGOffsetX2 = GPU2D.BGXRefInternal[0];
			cfg.BGOffsetY2 = GPU2D.BGYRefInternal[0];
			cfg.BGRotscale0_0 = GPU2D.BGRotA[0];
			cfg.BGRotscale0_1 = GPU2D.BGRotB[0];
			cfg.BGRotscale0_2 = GPU2D.BGRotC[0];
			cfg.BGRotscale0_3 = GPU2D.BGRotD[0];
		}
		else
		{
			cfg.BGOffsetX2 = GPU2D.BGXPos[2];
			if ( (GPU2D.BGCnt[2] & (1 << 6)) != 0 )
				cfg.BGOffsetY2 = (int)(GPU2D.BGYPos[2] + GPU2D.BGMosaicLine);
			else
				cfg.BGOffsetY2 = (int)(GPU2D.BGYPos[2] + line);
		}
		cfg.BGMosaicEnable2 = ((GPU2D.BGCnt[2] & (1 << 6)) != 0) ? (xmosaic ? 1 : 0) : 0;

		if ( bgmode >= 1 && bgmode <= 5 )
		{
			cfg.BGOffsetX3 = GPU2D.BGXRefInternal[1];
			cfg.BGOffsetY3 = GPU2D.BGYRefInternal[1];
			cfg.BGRotscale1_0 = GPU2D.BGRotA[1];
			cfg.BGRotscale1_1 = GPU2D.BGRotB[1];
			cfg.BGRotscale1_2 = GPU2D.BGRotC[1];
			cfg.BGRotscale1_3 = GPU2D.BGRotD[1];
		}
		else
		{
			cfg.BGOffsetX3 = GPU2D.BGXPos[3];
			if ( (GPU2D.BGCnt[3] & (1 << 6)) != 0 )
				cfg.BGOffsetY3 = (int)(GPU2D.BGYPos[3] + GPU2D.BGMosaicLine);
			else
				cfg.BGOffsetY3 = (int)(GPU2D.BGYPos[3] + line);
		}
		cfg.BGMosaicEnable3 = ((GPU2D.BGCnt[3] & (1 << 6)) != 0) ? (xmosaic ? 1 : 0) : 0;

		int palBase = Num * 0x400;
		cfg.BackColor = GPU.Palette[palBase] | (GPU.Palette[palBase + 1] << 8);

		cfg.MosaicSize0 = GPU2D.BGMosaicSize[0];
		cfg.MosaicSize1 = GPU2D.BGMosaicSize[1];
		cfg.MosaicSize2 = GPU2D.OBJMosaicSize[0];
		cfg.MosaicSize3 = GPU2D.OBJMosaicSize[1];

		uint winregs;
		if ( (dispcnt & 0xE000) != 0 )
			winregs = GPU2D.WinCnt[2];
		else
			winregs = 0xFF;

		if ( (dispcnt & (1 << 15)) != 0 )
			winregs |= (uint)GPU2D.WinCnt[3] << 8;
		else
			winregs |= 0xFF00;

		if ( (dispcnt & (1 << 14)) != 0 )
			winregs |= (uint)GPU2D.WinCnt[1] << 16;
		else
			winregs |= 0xFF0000;

		if ( (dispcnt & (1 << 13)) != 0 )
			winregs |= (uint)GPU2D.WinCnt[0] << 24;
		else
			winregs |= 0xFF000000;

		cfg.WinRegs = winregs;
		cfg.WinMask = 0;

		if ( ((dispcnt & (1 << 13)) != 0) && ((GPU2D.Win0Active & 0x1) != 0) )
		{
			int x0 = GPU2D.Win0Coords[0];
			int x1 = GPU2D.Win0Coords[1];
			if ( x0 <= x1 )
			{
				cfg.WinPos0 = x0;
				cfg.WinPos1 = x1;
				if ( GPU2D.Win0Active == 0x3 ) cfg.WinMask |= 1 << 0;
				cfg.WinMask |= 1 << 1;
				GPU2D.Win0Active &= 0xFD;
			}
			else
			{
				cfg.WinPos0 = x1;
				cfg.WinPos1 = x0;
				if ( GPU2D.Win0Active == 0x3 ) cfg.WinMask |= 1 << 0;
				cfg.WinMask |= 1 << 2;
				GPU2D.Win0Active |= 0x2;
			}
		}
		else
		{
			cfg.WinPos0 = 256;
			cfg.WinPos1 = 256;
		}

		if ( ((dispcnt & (1 << 14)) != 0) && ((GPU2D.Win1Active & 0x1) != 0) )
		{
			int x0 = GPU2D.Win1Coords[0];
			int x1 = GPU2D.Win1Coords[1];
			if ( x0 <= x1 )
			{
				cfg.WinPos2 = x0;
				cfg.WinPos3 = x1;
				if ( GPU2D.Win1Active == 0x3 ) cfg.WinMask |= 1 << 3;
				cfg.WinMask |= 1 << 4;
				GPU2D.Win1Active &= 0xFD;
			}
			else
			{
				cfg.WinPos2 = x1;
				cfg.WinPos3 = x0;
				if ( GPU2D.Win1Active == 0x3 ) cfg.WinMask |= 1 << 3;
				cfg.WinMask |= 1 << 5;
				GPU2D.Win1Active |= 0x2;
			}
		}
		else
		{
			cfg.WinPos2 = 256;
			cfg.WinPos3 = 256;
		}
	}

	private void UpdateLayerConfig()
	{
		int capturemask = Num != 0 ? 0x7 : 0x1F;
		if ( Num == 0 )
			GPU.GetCaptureInfo_ABG( CaptureInfoBG );
		else
			GPU.GetCaptureInfo_BBG( CaptureInfoBG );

		uint tilebase = 0;
		uint mapbase = 0;
		if ( Num == 0 )
		{
			tilebase = ((GPU2D.DispCnt >> 24) & 0x7) << 16;
			mapbase = ((GPU2D.DispCnt >> 27) & 0x7) << 16;
		}

		UpdateLayerTypes();

		for ( int layer = 0; layer < 4; layer++ )
		{
			int type = LayerType[layer];
			if ( type == 0 )
				continue;

			int bgcnt = GPU2D.BGCnt[layer];
			int size = bgcnt >> 14;
			ref sBGConfig cfg = ref LayerConfig[layer];

			cfg.TileOffset = (int)tilebase + (((bgcnt >> 2) & 0xF) << 14);
			cfg.MapOffset = (int)mapbase + (((bgcnt >> 8) & 0x1F) << 11);
			cfg.PalOffset = 0;

			uint tileStart = (uint)cfg.TileOffset;
			uint mapStart = (uint)cfg.MapOffset;

			if ( layer == 0 && (GPU2D.DispCnt & (1 << 3)) != 0 )
			{
				SetLayerSize( ref cfg, 256, 192 );
				cfg.Type = 6;
				cfg.Clamp = 1;

				SetVRAMRange( layer, Unmapped, Unmapped, Unmapped, Unmapped );
			}
			else if ( type == 1 )
			{
				SetLayerSize( ref cfg, (size & 1) != 0 ? 512 : 256, (size & 2) != 0 ? 512 : 256 );
				uint mapSize = size == 0 ? 0x800u : size == 3 ? 0x2000u : 0x1000u;

				bool color256 = (bgcnt & (1 << 7)) != 0;
				cfg.Type = color256 ? 1 : 0;
				if ( color256 )
					cfg.PalOffset = GetExtPalOffset( layer, bgcnt );
				cfg.Clamp = 0;

				SetVRAMRange( layer, tileStart, color256 ? 0x10000u : 0x8000u, mapStart, mapSize );
			}
			else if ( type == 2 )
			{
				SetLayerSize( ref cfg, 128 << size, 128 << size );
				cfg.Type = 2;
				cfg.Clamp = (bgcnt & (1 << 13)) != 0 ? 0 : 1;

				SetVRAMRange( layer, tileStart, 0x4000, mapStart, 0x100u << (size * 2) );
			}
			else if ( type == 3 )
			{
				if ( (bgcnt & (1 << 7)) != 0 )
				{
					UpdateBitmapLayer( layer, bgcnt, capturemask, ref cfg );
				}
				else
				{
					SetLayerSize( ref cfg, 128 << size, 128 << size );
					cfg.Type = 3;
					cfg.PalOffset = GetExtPalOffset( layer, bgcnt );

					SetVRAMRange( layer, tileStart, 0x10000, mapStart, 0x200u << (size * 2) );
				}

				cfg.Clamp = (bgcnt & (1 << 13)) != 0 ? 0 : 1;
			}
			else
			{
				uint mapSize;
				switch ( size )
				{
					case 0: SetLayerSize( ref cfg, 512, 1024 ); mapSize = 0x80000; break;
					case 1: SetLayerSize( ref cfg, 1024, 512 ); mapSize = 0x80000; break;
					case 2: SetLayerSize( ref cfg, 512, 256 ); mapSize = 0x20000; break;
					default: SetLayerSize( ref cfg, 512, 512 ); mapSize = 0x40000; break;
				}

				cfg.Type = 4;
				cfg.TileOffset = 0;
				cfg.MapOffset = 0;
				cfg.Clamp = (bgcnt & (1 << 13)) != 0 ? 0 : 1;

				SetVRAMRange( layer, Unmapped, Unmapped, mapStart, mapSize );
			}
		}

		Commands.Record( RenderOp.UploadLayerConfig, Num, start: Commands.LayerConfigs.Add( LayerConfig, 0, 4 ), count: 4 );
	}

	private void UpdateLayerTypes()
	{
		(LayerType[0], LayerType[1], LayerType[2], LayerType[3]) = (GPU2D.DispCnt & 0x7) switch
		{
			0 => (1, 1, 1, 1),
			1 => (1, 1, 1, 2),
			2 => (1, 1, 2, 2),
			3 => (1, 1, 1, 3),
			4 => (1, 1, 2, 3),
			5 => (1, 1, 3, 3),
			6 => (0, 0, 4, 0),
			_ => (1, 1, 0, 0)
		};
	}

	private static void SetLayerSize( ref sBGConfig cfg, int width, int height )
	{
		cfg.SizeX = width;
		cfg.SizeY = height;
	}

	private int GetExtPalOffset( int layer, int bgcnt )
	{
		if ( (DispCnt & (1 << 30)) == 0 )
			return 0;

		int paloff = layer;
		if ( layer < 2 && (bgcnt & (1 << 13)) != 0 )
			paloff += 2;
		return 1 + (16 * paloff);
	}

	private void UpdateBitmapLayer( int layer, int bgcnt, int capturemask, ref sBGConfig cfg )
	{
		uint mapSize;
		switch ( bgcnt >> 14 )
		{
			case 0: SetLayerSize( ref cfg, 128, 128 ); mapSize = 0x4000; break;
			case 1: SetLayerSize( ref cfg, 256, 256 ); mapSize = 0x10000; break;
			case 2: SetLayerSize( ref cfg, 512, 256 ); mapSize = 0x20000; break;
			default: SetLayerSize( ref cfg, 512, 512 ); mapSize = 0x40000; break;
		}

		int tileoffset = 0;
		int mapoffset = ((bgcnt >> 8) & 0x1F) << 14;

		SetVRAMRange( layer, Unmapped, Unmapped, (uint)mapoffset, mapSize );

		if ( (bgcnt & (1 << 2)) != 0 )
		{
			mapSize <<= 1;

			int capblock = -1;
			if ( cfg.SizeX is 128 or 256 )
			{
				int start = mapoffset >> 14;
				int end = (mapoffset + (int)mapSize + 0x3FFF) >> 14;
				capblock = FindCaptureBlock( CaptureInfoBG, start, end, capturemask );
			}

			if ( capblock == -1 )
			{
				cfg.Type = 5;
			}
			else if ( cfg.SizeX == 128 )
			{
				cfg.Type = 7;
				tileoffset = capblock;
				mapoffset = (mapoffset >> 8) & 0x7F;
			}
			else
			{
				cfg.Type = 8;
				tileoffset = capblock >> 2;
				mapoffset = (mapoffset >> 9) & 0xFF;
			}
		}
		else
		{
			cfg.Type = 4;
		}

		cfg.TileOffset = tileoffset;
		cfg.MapOffset = mapoffset;
	}

	private static int FindCaptureBlock( int[] info, int start, int end, int mask )
	{
		int capblock = -1;
		for ( int b = start; b < end; b++ )
		{
			int block = info[b & mask];
			if ( block != -1 )
				capblock = block;
		}
		return capblock;
	}

	private void UpdateOAM( int ystart, int yend )
	{
		for ( int i = 0; i < 32; i++ )
		{
			Rotscale[i].X = (short)ReadOAM( (i * 16) + 3 );
			Rotscale[i].Y = (short)ReadOAM( (i * 16) + 7 );
			Rotscale[i].Z = (short)ReadOAM( (i * 16) + 11 );
			Rotscale[i].W = (short)ReadOAM( (i * 16) + 15 );
		}

		uint dispcnt = GPU2D.DispCnt;

		if ( Num == 0 )
			GPU.GetCaptureInfo_AOBJ( CaptureInfoOBJ );
		else
			GPU.GetCaptureInfo_BOBJ( CaptureInfoOBJ );
		int objcapturemask = Num == 0 ? 0xF : 0x7;

		for ( int sprnum = 0; sprnum < 128; sprnum++ )
		{
			int attr0 = ReadOAM( sprnum * 4 + 0 );
			int attr1 = ReadOAM( sprnum * 4 + 1 );

			int sprtype = (attr0 >> 8) & 0x3;
			if ( sprtype == 2 )
				continue;

			int xpos = (attr1 << 23) >> 23;
			int ypos = (attr0 << 24) >> 24;

			int sizeparam = (attr0 >> 14) | ((attr1 & 0xC000) >> 12);
			int width = SpriteWidthTab[sizeparam];
			int height = SpriteHeightTab[sizeparam];
			int boundwidth = width;
			int boundheight = height;
			if ( sprtype == 3 )
			{
				boundwidth <<= 1;
				boundheight <<= 1;
			}

			if ( xpos <= -boundwidth )
				continue;

			bool yc0 = ((ypos + boundheight) > ystart) && (ypos < yend);
			bool yc1 = (((ypos & 0xFF) + boundheight) > ystart) && ((ypos & 0xFF) < yend);
			if ( !(yc0 || yc1) )
				continue;

			int attr2 = ReadOAM( sprnum * 4 + 2 );
			int sprmode = (attr0 >> 10) & 0x3;
			if ( sprmode == 3 )
			{
				if ( (dispcnt & 0x60) == 0x60 )
					continue;
				if ( (attr2 >> 12) == 0 )
					continue;
			}

			if ( NumSprites >= 128 )
				break;

			sOAM spr = default;
			spr.PositionX = xpos;
			spr.PositionY = ypos;
			spr.SizeX = width;
			spr.SizeY = height;
			spr.BoundSizeX = boundwidth;
			spr.BoundSizeY = boundheight;

			if ( (sprtype & 1) != 0 )
			{
				spr.FlipX = 0;
				spr.FlipY = 0;
				spr.Rotscale = (attr1 >> 9) & 0x1F;
			}
			else
			{
				spr.FlipX = ((attr1 & (1 << 12)) != 0) ? 1 : 0;
				spr.FlipY = ((attr1 & (1 << 13)) != 0) ? 1 : 0;
				spr.Rotscale = -1;
			}

			spr.OBJMode = sprmode;
			spr.Mosaic = (((attr0 & (1 << 12)) != 0) && (sprmode != 2)) ? 1 : 0;
			spr.BGPrio = (attr2 >> 10) & 0x3;

			int tilenum = attr2 & 0x3FF;

			if ( sprmode == 3 )
			{
				spr.Type = 2;
				if ( (dispcnt & (1 << 6)) != 0 )
				{
					spr.TileOffset = tilenum << (7 + (int)((dispcnt >> 22) & 0x1));
					spr.TileStride = width * 2;
				}
				else
				{
					bool is256 = (dispcnt & (1 << 5)) != 0;
					if ( is256 )
					{
						spr.TileOffset = ((tilenum & 0x01F) << 4) + ((tilenum & 0x3E0) << 7);
						spr.TileStride = 256 * 2;
					}
					else
					{
						spr.TileOffset = ((tilenum & 0x00F) << 4) + ((tilenum & 0x3F0) << 7);
						spr.TileStride = 128 * 2;
					}

					int start = spr.TileOffset >> 14;
					int end = (spr.TileOffset + (height * spr.TileStride) + 0x3FFF) >> 14;
					int capblock = FindCaptureBlock( CaptureInfoOBJ, start, end, objcapturemask );
					if ( capblock != -1 )
					{
						if ( !is256 )
						{
							spr.Type = 3;
							spr.TileStride = capblock;
							spr.TileOffset &= 0x7FFF;
						}
						else
						{
							spr.Type = 4;
							spr.TileStride = capblock >> 2;
							spr.TileOffset &= 0x1FFFF;
						}
					}
				}
				spr.PalOffset = 1 + (attr2 >> 12);
			}
			else
			{
				if ( (dispcnt & (1 << 4)) != 0 )
				{
					spr.TileOffset = tilenum << (5 + (int)((dispcnt >> 20) & 0x3));
					spr.TileStride = (width >> 3) * 32;
					if ( (attr0 & (1 << 13)) != 0 )
						spr.TileStride <<= 1;
				}
				else
				{
					spr.TileOffset = tilenum << 5;
					spr.TileStride = 32 * 32;
				}

				if ( (attr0 & (1 << 13)) != 0 )
				{
					spr.Type = 1;
					if ( (dispcnt & (1 << 31)) != 0 )
						spr.PalOffset = 1 + (attr2 >> 12);
					else
						spr.PalOffset = 0;
				}
				else
				{
					spr.Type = 0;
					spr.PalOffset = (attr2 >> 12) << 4;
				}
			}

			SpriteConfig[NumSprites] = spr;
			NumSprites++;

			if ( spr.Mosaic != 0 && GPU2D.OBJMosaicSize[0] > 0 )
				SpriteUseMosaic = true;
		}

		int rotscales = Commands.Rotscales.Add( Rotscale, 0, 32 );
		Commands.Record( RenderOp.UploadSpriteConfig, Num, rotscales, start: Commands.Sprites.Add( SpriteConfig, 0, NumSprites ), count: NumSprites );
	}

	private sCompositorConfig GetCompositorConfig()
	{
		return new sCompositorConfig
		{
			BGPrio0 = GetBGPriority( 0 ),
			BGPrio1 = GetBGPriority( 1 ),
			BGPrio2 = GetBGPriority( 2 ),
			BGPrio3 = GetBGPriority( 3 ),
			EnableOBJ = (LayerEnable & (1 << 4)) != 0 ? 1 : 0,
			Enable3D = (DispCnt & (1 << 3)) != 0 ? 1 : 0,
			BlendCnt = BlendCnt,
			BlendEffect = (BlendCnt >> 6) & 0x3,
			BlendCoef0 = EVA,
			BlendCoef1 = EVB,
			BlendCoef2 = EVY
		};
	}

	private int GetBGPriority( int layer ) => (LayerEnable & (1 << layer)) != 0 ? BGCnt[layer] & 0x3 : -1;
}
