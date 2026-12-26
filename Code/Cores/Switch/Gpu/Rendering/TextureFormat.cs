namespace Emulotl.Switch;

public enum TexelConversion : byte
{
	None,
	Green6,
	Alpha1,
	Alpha1First,
	Nibbles,
	NibblePair,
	SignedBytes,
	SignedShorts,
	SignedBlock,
	SignedBlockPair,
	SharedExponent,
	WideRgb,
	DepthLow,
	DepthHigh,
	DepthPair,
	Integers,
	PackedIntegers,
	SignedWideBlock,
	Astc,
}

public readonly record struct TextureFormat( ImageFormat Host, int BlockSize, int BlockWidth = 1, int BlockHeight = 1,
	TexelConversion Conversion = TexelConversion.None, int Components = 4, bool IsSigned = false )
{
	private const int SignedNormal = 1;
	private const int SignedInteger = 3;
	private const int UnsignedInteger = 4;
	private const int Float = 7;

	public int HostBlockWidth => Conversion == TexelConversion.None ? BlockWidth : 1;
	public int HostBlockHeight => Conversion == TexelConversion.None ? BlockHeight : 1;

	public int HostBlockSize => Host switch
	{
		_ when Conversion == TexelConversion.None => BlockSize,
		ImageFormat.RGBA32323232F => 16,
		ImageFormat.RGBA16161616F or ImageFormat.RG3232F => 8,
		_ => 4,
	};

	public static bool TryGet( uint format, out TextureFormat result )
	{
		int size = (int)(format & 0x7F);
		int type = (int)(format >> 7 & 7);
		bool isInteger = type is SignedInteger or UnsignedInteger;
		result = size switch
		{
			0x24 => new TextureFormat( ImageFormat.DXT1, 8, 4, 4 ),
			0x25 => new TextureFormat( ImageFormat.DXT3, 16, 4, 4 ),
			0x26 => new TextureFormat( ImageFormat.DXT5, 16, 4, 4 ),
			0x27 when type == SignedNormal => new TextureFormat( ImageFormat.RGBA16161616F, 8, 4, 4, TexelConversion.SignedBlock ),
			0x27 => new TextureFormat( ImageFormat.ATI1N, 8, 4, 4 ),
			0x28 when type == SignedNormal => new TextureFormat( ImageFormat.RGBA16161616F, 16, 4, 4, TexelConversion.SignedBlockPair ),
			0x28 => new TextureFormat( ImageFormat.ATI2N, 16, 4, 4 ),
			0x40 => Astc( 4, 4 ),
			0x41 => Astc( 5, 5 ),
			0x42 => Astc( 6, 6 ),
			0x44 => Astc( 8, 8 ),
			0x45 => Astc( 10, 10 ),
			0x46 => Astc( 12, 12 ),
			0x50 => Astc( 5, 4 ),
			0x51 => Astc( 6, 5 ),
			0x52 => Astc( 8, 6 ),
			0x53 => Astc( 10, 8 ),
			0x54 => Astc( 12, 10 ),
			0x55 => Astc( 8, 5 ),
			0x56 => Astc( 10, 5 ),
			0x57 => Astc( 10, 6 ),
			0x10 => new TextureFormat( ImageFormat.RGBA16161616F, Bc6Decoder.BlockSize, 4, 4, TexelConversion.SignedWideBlock ),
			0x11 => new TextureFormat( ImageFormat.BC6H, 16, 4, 4 ),
			0x17 => new TextureFormat( ImageFormat.BC7, 16, 4, 4 ),
			0x29 => new TextureFormat( ImageFormat.R32F, 4, Conversion: TexelConversion.DepthHigh ),
			0x0E => new TextureFormat( ImageFormat.R32F, 4, Conversion: TexelConversion.DepthHigh ),
			0x2A or 0x2B => new TextureFormat( ImageFormat.R32F, 4, Conversion: TexelConversion.DepthLow ),
			0x2F => new TextureFormat( ImageFormat.R32F, 4 ),
			0x05 or 0x30 => new TextureFormat( ImageFormat.R32F, 8, Conversion: TexelConversion.DepthPair ),
			0x3A => new TextureFormat( ImageFormat.R16, 2 ),
			0x0F => new TextureFormat( ImageFormat.R32F, 4 ),
			0x03 when isInteger => Integer( 4, 8, type ),
			0x07 or 0x08 when isInteger => Integer( 4, 4, type ),
			0x09 when isInteger => new TextureFormat( ImageFormat.RGBA32323232F, 4, Conversion: TexelConversion.PackedIntegers ),
			0x0C when isInteger => Integer( 2, 4, type ),
			0x18 when isInteger => Integer( 2, 2, type ),
			0x1B when isInteger => Integer( 1, 2, type ),
			0x1D when isInteger => Integer( 1, 1, type ),
			0x01 => new TextureFormat( ImageFormat.RGBA32323232F, 16 ),
			0x02 => new TextureFormat( ImageFormat.RGBA32323232F, 12, Conversion: TexelConversion.WideRgb ),
			0x03 when type == Float => new TextureFormat( ImageFormat.RGBA16161616F, 8 ),
			0x03 when type == SignedNormal => new TextureFormat( ImageFormat.RGBA16161616F, 8, Conversion: TexelConversion.SignedShorts, Components: 4 ),
			0x03 => new TextureFormat( ImageFormat.RGBA16161616, 8 ),
			0x04 => new TextureFormat( ImageFormat.RG3232F, 8 ),
			0x07 or 0x08 when type == SignedNormal => new TextureFormat( ImageFormat.RGBA16161616F, 4, Conversion: TexelConversion.SignedBytes, Components: 4 ),
			0x07 or 0x08 => new TextureFormat( ImageFormat.RGBA8888, 4 ),
			0x09 => new TextureFormat( ImageFormat.RGBA1010102, 4 ),
			0x0C when type == Float => new TextureFormat( ImageFormat.RG1616F, 4 ),
			0x0C when type == SignedNormal => new TextureFormat( ImageFormat.RGBA16161616F, 4, Conversion: TexelConversion.SignedShorts, Components: 2 ),
			0x0C => new TextureFormat( ImageFormat.RG1616, 4 ),
			0x12 => new TextureFormat( ImageFormat.RGBA8888, 2, Conversion: TexelConversion.Nibbles ),
			0x13 => new TextureFormat( ImageFormat.RGBA8888, 2, Conversion: TexelConversion.Alpha1First ),
			0x14 => new TextureFormat( ImageFormat.RGBA8888, 2, Conversion: TexelConversion.Alpha1 ),
			0x15 => new TextureFormat( ImageFormat.RGBA8888, 2, Conversion: TexelConversion.Green6 ),
			0x18 when type == SignedNormal => new TextureFormat( ImageFormat.RGBA16161616F, 2, Conversion: TexelConversion.SignedBytes, Components: 2 ),
			0x18 => new TextureFormat( ImageFormat.IA88, 2 ),
			0x1B when type == Float => new TextureFormat( ImageFormat.R16F, 2 ),
			0x1B when type == SignedNormal => new TextureFormat( ImageFormat.RGBA16161616F, 2, Conversion: TexelConversion.SignedShorts, Components: 1 ),
			0x1B => new TextureFormat( ImageFormat.R16, 2 ),
			0x1D when type == SignedNormal => new TextureFormat( ImageFormat.RGBA16161616F, 1, Conversion: TexelConversion.SignedBytes, Components: 1 ),
			0x1D => new TextureFormat( ImageFormat.A8, 1 ),
			0x1E => new TextureFormat( ImageFormat.RGBA8888, 1, Conversion: TexelConversion.NibblePair ),
			0x20 => new TextureFormat( ImageFormat.RGBA16161616F, 4, Conversion: TexelConversion.SharedExponent ),
			0x21 => new TextureFormat( ImageFormat.R11G11B10F, 4 ),
			_ => default,
		};
		return result.BlockSize != 0;
	}

	public static uint FromSurface( uint format )
	{
		const uint AllFloat = Float * 0b001001001001 << 7;
		const uint AllUnsigned = 2 * 0b001001001001 << 7;
		const uint AllSigned = SignedNormal * 0b001001001001 << 7;
		const uint AllSignedIntegers = SignedInteger * 0b001001001001 << 7;
		const uint AllIntegers = UnsignedInteger * 0b001001001001 << 7;

		return format switch
		{
			0xC0 or 0xC3 => 0x01 | AllFloat,
			0xC1 or 0xC4 => 0x01 | AllSignedIntegers,
			0xC2 or 0xC5 => 0x01 | AllIntegers,
			0xC6 => 0x03 | AllUnsigned,
			0xC7 => 0x03 | AllSigned,
			0xC8 => 0x03 | AllSignedIntegers,
			0xC9 => 0x03 | AllIntegers,
			0xCA or 0xCE => 0x03 | AllFloat,
			0xCB => 0x04 | AllFloat,
			0xCC => 0x04 | AllSignedIntegers,
			0xCD => 0x04 | AllIntegers,
			0xCF or 0xE6 or 0xD0 or 0xE7 or 0xD5 or 0xF9 or 0xD6 or 0xFA => 0x08 | AllUnsigned,
			0xD1 or 0xDF => 0x09 | AllUnsigned,
			0xD2 => 0x09 | AllIntegers,
			0xD7 => 0x08 | AllSigned,
			0xD8 => 0x08 | AllSignedIntegers,
			0xD9 => 0x08 | AllIntegers,
			0xDA => 0x0C | AllUnsigned,
			0xDB => 0x0C | AllSigned,
			0xDC => 0x0C | AllSignedIntegers,
			0xDD => 0x0C | AllIntegers,
			0xDE => 0x0C | AllFloat,
			0xE0 => 0x21 | AllFloat,
			0xE3 => 0x0F | AllSignedIntegers,
			0xE4 => 0x0F | AllIntegers,
			0xE5 => 0x0F | AllFloat,
			0xE8 => 0x15 | AllUnsigned,
			0xE9 or 0xF8 => 0x14 | AllUnsigned,
			0xEA => 0x18 | AllUnsigned,
			0xEB => 0x18 | AllSigned,
			0xEC => 0x18 | AllSignedIntegers,
			0xED => 0x18 | AllIntegers,
			0xEE => 0x1B | AllUnsigned,
			0xEF => 0x1B | AllSigned,
			0xF0 => 0x1B | AllSignedIntegers,
			0xF1 => 0x1B | AllIntegers,
			0xF2 => 0x1B | AllFloat,
			0xF3 => 0x1D | AllUnsigned,
			0xF4 => 0x1D | AllSigned,
			0xF5 => 0x1D | AllSignedIntegers,
			0xF6 => 0x1D | AllIntegers,
			_ => 0,
		};
	}

	private static TextureFormat Integer( int components, int size, int type )
	{
		ImageFormat host = components switch
		{
			1 => ImageFormat.R32F,
			2 => ImageFormat.RG3232F,
			_ => ImageFormat.RGBA32323232F,
		};
		return new TextureFormat( host, size, Conversion: TexelConversion.Integers, Components: components, IsSigned: type == SignedInteger );
	}

	private static TextureFormat Astc( int width, int height ) => new( ImageFormat.RGBA8888, AstcDecoder.BlockSize, width, height, TexelConversion.Astc );
}
