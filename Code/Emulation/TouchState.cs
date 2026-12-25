namespace Emulotl;

public static class TouchState
{
	public const int Released = 0;

	private const int Down = unchecked((int)0x80000000);

	public static int Pack( int x, int y ) => Down | x << 12 | y;

	public static void Apply( IEmulatorCore core, int state ) =>
		core.SetTouch( (state & Down) != 0, state >> 12 & 0xFFF, state & 0xFFF );
}
