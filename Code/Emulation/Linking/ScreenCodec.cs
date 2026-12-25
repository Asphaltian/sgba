namespace Emulotl;

internal static class ScreenCodec
{
	public const int BlockRows = 8;
	public const int SourceBytesPerPixel = 4;
	public const int StreamBytesPerPixel = 3;

	public static int CountBlocks( ScreenSpec[] screens )
	{
		int blocks = 0;
		foreach ( ScreenSpec screen in screens )
			blocks += screen.Height / BlockRows;
		return blocks;
	}

	public static int CountPixels( ScreenSpec[] screens )
	{
		int pixels = 0;
		foreach ( ScreenSpec screen in screens )
			pixels += screen.Width * screen.Height;
		return pixels;
	}

	public static int MaskLength( int blocks ) => (blocks + 7) / 8;
}
