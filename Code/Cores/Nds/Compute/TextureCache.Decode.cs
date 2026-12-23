namespace Emulotl.Nds;

public sealed partial class TextureCache
{
	private ushort ReadTexU16( uint addr ) => BitConverter.ToUInt16( GPU.VRAMFlat_Texture, (int)(addr & 0x7FFFF) );
	private byte ReadTexU8( uint addr ) => GPU.VRAMFlat_Texture[addr & 0x7FFFF];
	private uint ReadTexU32( uint addr ) => BitConverter.ToUInt32( GPU.VRAMFlat_Texture, (int)(addr & 0x7FFFF) );
	private ushort ReadPalU16( uint addr ) => BitConverter.ToUInt16( GPU.VRAMFlat_TexPal, (int)(addr & 0x1FFFF) );

	public static uint ConvertRGB5ToRGB6( ushort val )
	{
		uint r = (uint)((val & 0x1F) << 1);
		uint g = (uint)((val & 0x3E0) >> 4);
		uint b = (uint)((val & 0x7C00) >> 9);
		if ( r != 0 ) r++;
		if ( g != 0 ) g++;
		if ( b != 0 ) b++;
		return r | (g << 8) | (b << 16);
	}

	private static ushort ColorAvg( ushort c0, ushort c1 )
	{
		uint r0 = (uint)(c0 & 0x001F), g0 = (uint)(c0 & 0x03E0), b0 = (uint)(c0 & 0x7C00);
		uint r1 = (uint)(c1 & 0x001F), g1 = (uint)(c1 & 0x03E0), b1 = (uint)(c1 & 0x7C00);
		uint r = (r0 + r1) >> 1;
		uint g = ((g0 + g1) >> 1) & 0x03E0;
		uint b = ((b0 + b1) >> 1) & 0x7C00;
		return (ushort)(r | g | b);
	}

	private static ushort Color5of3( ushort c0, ushort c1 )
	{
		uint r0 = (uint)(c0 & 0x001F), g0 = (uint)(c0 & 0x03E0), b0 = (uint)(c0 & 0x7C00);
		uint r1 = (uint)(c1 & 0x001F), g1 = (uint)(c1 & 0x03E0), b1 = (uint)(c1 & 0x7C00);
		uint r = (r0 * 5 + r1 * 3) >> 3;
		uint g = ((g0 * 5 + g1 * 3) >> 3) & 0x03E0;
		uint b = ((b0 * 5 + b1 * 3) >> 3) & 0x7C00;
		return (ushort)(r | g | b);
	}

	private static ushort Color3of5( ushort c0, ushort c1 )
	{
		uint r0 = (uint)(c0 & 0x001F), g0 = (uint)(c0 & 0x03E0), b0 = (uint)(c0 & 0x7C00);
		uint r1 = (uint)(c1 & 0x001F), g1 = (uint)(c1 & 0x03E0), b1 = (uint)(c1 & 0x7C00);
		uint r = (r0 * 3 + r1 * 5) >> 3;
		uint g = ((g0 * 3 + g1 * 5) >> 3) & 0x03E0;
		uint b = ((b0 * 3 + b1 * 5) >> 3) & 0x7C00;
		return (ushort)(r | g | b);
	}

	private void DecodeBitmap( int width, int height, uint addr )
	{
		for ( int i = 0; i < width * height; i++ )
		{
			ushort value = ReadTexU16( addr + (uint)i * 2 );
			_decoded[i] = ConvertRGB5ToRGB6( value ) | ((value & 0x8000) != 0 ? 0x1F000000u : 0);
		}
	}

	private void DecodeAlphaIndexed( int width, int height, uint addr, uint palAddr, int alphaBits, int indexBits )
	{
		for ( int i = 0; i < width * height; i++ )
		{
			byte val = ReadTexU8( addr + (uint)i );
			uint index = (uint)(val & ((1 << indexBits) - 1));
			uint alpha = (uint)((val >> indexBits) & ((1 << alphaBits) - 1));
			if ( alphaBits != 5 )
				alpha = alpha * 4 + alpha / 2;

			_decoded[i] = ConvertRGB5ToRGB6( ReadPalU16( palAddr + index * 2 ) ) | (alpha << 24);
		}
	}

	private void DecodePaletted( int width, int height, uint addr, uint palAddr, int colorBits, bool color0Transparent )
	{
		int texelsPerWord = 16 / colorBits;
		uint indexMask = (1u << colorBits) - 1;
		int words = width * height / texelsPerWord;
		for ( int word = 0; word < words; word++ )
		{
			uint val = ReadTexU16( addr + (uint)word * 2 );
			for ( int i = 0; i < texelsPerWord; i++ )
			{
				uint index = val & indexMask;
				val >>= colorBits;

				bool transparent = color0Transparent && index == 0;
				_decoded[(word * texelsPerWord) + i] = ConvertRGB5ToRGB6( ReadPalU16( palAddr + index * 2 ) ) | (transparent ? 0 : 0x1F000000u);
			}
		}
	}

	private void DecodeCompressed( int width, int height, uint addr, uint addrAux, uint palAddr )
	{
		for ( int y = 0; y < height / 4; y++ )
		{
			for ( int x = 0; x < width / 4; x++ )
			{
				uint data = ReadTexU32( addr + (uint)((x + y * (width / 4)) * 4) );
				ushort auxData = ReadTexU16( addrAux + (uint)((x + y * (width / 4)) * 2) );

				uint paletteOffset = palAddr + (uint)(auxData & 0x3FFF) * 4;
				ushort color0 = (ushort)(ReadPalU16( paletteOffset ) | 0x8000);
				ushort color1 = (ushort)(ReadPalU16( paletteOffset + 2 ) | 0x8000);
				ushort color2 = (ushort)(ReadPalU16( paletteOffset + 4 ) | 0x8000);
				ushort color3 = (ushort)(ReadPalU16( paletteOffset + 6 ) | 0x8000);

				switch ( (auxData >> 14) & 0x3 )
				{
					case 0:
						color3 = 0;
						break;
					case 1:
						color2 = (ushort)(ColorAvg( color0, color1 ) | 0x8000);
						color3 = 0;
						break;
					case 2:
						break;
					case 3:
						color2 = (ushort)(Color5of3( color0, color1 ) | 0x8000);
						color3 = (ushort)(Color3of5( color0, color1 ) | 0x8000);
						break;
				}

				ulong packed = color0 | ((ulong)color1 << 16) | ((ulong)color2 << 32) | ((ulong)color3 << 48);

				for ( int j = 0; j < 4; j++ )
				{
					for ( int i = 0; i < 4; i++ )
					{
						int colorIdx = 16 * (int)((data >> (2 * (i + j * 4))) & 0x3);
						ushort color = (ushort)((packed >> colorIdx) & 0xFFFF);
						_decoded[x * 4 + i + (y * 4 + j) * width] = ConvertRGB5ToRGB6( color ) | ((color & 0x8000) != 0 ? 0x1F000000u : 0);
					}
				}
			}
		}
	}
}
