namespace Emulotl.Switch;

public readonly record struct SurfaceFormat( ImageFormat Host, int TexelSize, bool IsLinearized = false,
	bool IsReversed = false, bool IsSigned = false, bool IsImage = false, bool IsInteger = false )
{
	public bool IsDepth => Host is ImageFormat.D32 or ImageFormat.D32FS8;
	public bool HasStencil => Host == ImageFormat.D32FS8;

	public static SurfaceFormat Image => new( ImageFormat.R32F, sizeof( uint ), IsImage: true );

	public OutputRange Range => IsLinearized ? OutputRange.Unsigned : IsSigned ? OutputRange.Signed : OutputRange.Full;

	public int HostTexelSize => Host switch
	{
		ImageFormat.RGBA32323232F => 16,
		ImageFormat.RGBA16161616 or ImageFormat.RGBA16161616F or ImageFormat.RG3232F => 8,
		ImageFormat.R16 or ImageFormat.R16F => 2,
		ImageFormat.A8 => 1,
		_ => 4,
	};

	public static bool TryGetColor( uint format, out SurfaceFormat result )
	{
		result = format switch
		{
			0xC0 or 0xC3 => new SurfaceFormat( ImageFormat.RGBA32323232F, 16 ),
			0xC1 or 0xC2 or 0xC4 or 0xC5 => Integer( ImageFormat.RGBA32323232F, 16 ),
			0xC6 => new SurfaceFormat( ImageFormat.RGBA16161616, 8 ),
			0xC7 => new SurfaceFormat( ImageFormat.RGBA32323232F, 8, IsSigned: true ),
			0xC8 or 0xC9 => Integer( ImageFormat.RGBA32323232F, 8 ),
			0xCA or 0xCE => new SurfaceFormat( ImageFormat.RGBA16161616F, 8 ),
			0xCB => new SurfaceFormat( ImageFormat.RG3232F, 8 ),
			0xCC or 0xCD => Integer( ImageFormat.RG3232F, 8 ),
			0xCF or 0xE6 => new SurfaceFormat( ImageFormat.RGBA8888, 4, false, true ),
			0xD0 or 0xE7 => new SurfaceFormat( ImageFormat.RGBA16161616F, 4, true, true ),
			0xD1 => new SurfaceFormat( ImageFormat.RGBA1010102, 4 ),
			0xD2 or 0xD8 or 0xD9 => Integer( ImageFormat.RGBA32323232F, 4 ),
			0xD5 or 0xF9 => new SurfaceFormat( ImageFormat.RGBA8888, 4 ),
			0xD6 or 0xFA => new SurfaceFormat( ImageFormat.RGBA16161616F, 4, true ),
			0xD7 => new SurfaceFormat( ImageFormat.RGBA16161616F, 4, IsSigned: true ),
			0xDA => new SurfaceFormat( ImageFormat.RG1616, 4 ),
			0xDB => new SurfaceFormat( ImageFormat.RG3232F, 4, IsSigned: true ),
			0xDC or 0xDD => Integer( ImageFormat.RG3232F, 4 ),
			0xDE => new SurfaceFormat( ImageFormat.RG1616F, 4 ),
			0xDF => new SurfaceFormat( ImageFormat.RGBA1010102, 4, false, true ),
			0xE0 => new SurfaceFormat( ImageFormat.R11G11B10F, 4 ),
			0xE3 or 0xE4 => Integer( ImageFormat.R32F, 4 ),
			0xE5 => new SurfaceFormat( ImageFormat.R32F, 4 ),
			0xE8 or 0xE9 or 0xF8 => new SurfaceFormat( ImageFormat.RGBA8888, 2, false, true ),
			0xEA => new SurfaceFormat( ImageFormat.RG1616, 2 ),
			0xEB => new SurfaceFormat( ImageFormat.RG1616F, 2, IsSigned: true ),
			0xEC or 0xED => Integer( ImageFormat.RG3232F, 2 ),
			0xEE => new SurfaceFormat( ImageFormat.R16, 2 ),
			0xEF => new SurfaceFormat( ImageFormat.R32F, 2, IsSigned: true ),
			0xF0 or 0xF1 => Integer( ImageFormat.R32F, 2 ),
			0xF2 => new SurfaceFormat( ImageFormat.R16F, 2 ),
			0xF3 => new SurfaceFormat( ImageFormat.A8, 1 ),
			0xF4 => new SurfaceFormat( ImageFormat.R16F, 1, IsSigned: true ),
			0xF5 or 0xF6 => Integer( ImageFormat.R32F, 1 ),
			_ => default,
		};
		return result.TexelSize != 0;
	}

	private static SurfaceFormat Integer( ImageFormat host, int size ) => new( host, size, IsInteger: true );

	public static bool TryGetDepth( uint format, out SurfaceFormat result )
	{
		result = format switch
		{
			0x0A => new SurfaceFormat( ImageFormat.D32, 4 ),
			0x13 => new SurfaceFormat( ImageFormat.D32, 2 ),
			0x15 => new SurfaceFormat( ImageFormat.D32, 4 ),
			0x14 or 0x16 or 0x18 => new SurfaceFormat( ImageFormat.D32FS8, 4 ),
			0x17 => new SurfaceFormat( ImageFormat.D32FS8, 1 ),
			0x19 => new SurfaceFormat( ImageFormat.D32FS8, 8 ),
			_ => default,
		};
		return result.TexelSize != 0;
	}
}
