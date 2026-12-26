namespace Emulotl.Gb;

public static class GbPalette
{
	public const ushort White = 0x7FFF;
	public const ushort FirstShade = 0x8000;
	public const ushort ShadeOff = FirstShade + 4;

	private const double Gamma = 1.6;

	private static readonly Color32[] LcdShades =
	[
		new( 0xC6, 0xDE, 0x8C ), new( 0x84, 0xA5, 0x63 ), new( 0x39, 0x61, 0x39 ), new( 0x08, 0x18, 0x10 ), new( 0xD2, 0xE6, 0xA6 )
	];

	private static readonly byte[] PlainShades = [0xFF, 0xAA, 0x55, 0x00, 0xFF];

	private static readonly byte[] StreamedShades = [0xFE, 0xAA, 0x55, 0x01, 0xFD];

	private static readonly byte[] LcdCurve =
	[
		0, 6, 12, 20, 28, 36, 45, 56, 66, 76, 88, 100, 113, 125, 137, 149,
		161, 172, 182, 192, 202, 210, 218, 225, 232, 238, 243, 247, 250, 252, 254, 255
	];

	public static Color32[] BuildLcd()
	{
		Color32[] colors = new Color32[FirstShade + LcdShades.Length];
		for ( int i = 0; i < FirstShade; i++ )
			colors[i] = new Color32( LcdCurve[i & 0x1F], MixGreen( LcdCurve[i >> 5 & 0x1F], LcdCurve[i >> 10] ), LcdCurve[i >> 10] );
		LcdShades.CopyTo( colors, FirstShade );
		return colors;
	}

	public static Color32[] BuildPlain() => BuildPlain( PlainShades );

	public static Color32[] BuildStreamed() => BuildPlain( StreamedShades );

	public static ushort ReadStreamed( byte red, byte green, byte blue )
	{
		int shade = Array.IndexOf( StreamedShades, red );
		return (ushort)(shade >= 0 ? FirstShade + shade : red >> 3 | green >> 3 << 5 | blue >> 3 << 10);
	}

	private static Color32[] BuildPlain( byte[] shades )
	{
		Color32[] colors = new Color32[FirstShade + shades.Length];
		for ( int i = 0; i < FirstShade; i++ )
			colors[i] = new Color32( Widen( i & 0x1F ), Widen( i >> 5 & 0x1F ), Widen( i >> 10 ) );
		for ( int i = 0; i < shades.Length; i++ )
			colors[FirstShade + i] = new Color32( shades[i], shades[i], shades[i] );
		return colors;
	}

	private static byte Widen( int channel ) => (byte)(channel << 3 | channel >> 2);

	private static byte MixGreen( byte green, byte blue )
	{
		double mixed = (Math.Pow( green / 255.0, Gamma ) * 3 + Math.Pow( blue / 255.0, Gamma )) / 4;
		return (byte)(Math.Pow( mixed, 1 / Gamma ) * 255 + 0.5);
	}
}
