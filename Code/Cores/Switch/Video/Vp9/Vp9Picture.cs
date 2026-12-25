namespace Emulotl.Switch;

public sealed class Vp9Picture
{
	public const int PlaneCount = 3;

	private const int Alignment = 64;
	private const int Overread = 16;

	public readonly int Width;
	public readonly int Height;
	public readonly VideoPlane[] Planes;

	public Vp9Picture( int width, int height )
	{
		Width = width;
		Height = height;
		int stride = width + Alignment - 1 & -Alignment;
		int lines = height + Alignment - 1 & -Alignment;
		Planes =
		[
			CreatePlane( width, height, stride, lines ),
			CreatePlane( width + 1 >> 1, height + 1 >> 1, stride / 2, lines / 2 ),
			CreatePlane( width + 1 >> 1, height + 1 >> 1, stride / 2, lines / 2 ),
		];
	}

	private static VideoPlane CreatePlane( int width, int height, int stride, int lines ) => new( new byte[stride * lines + Overread], width, height, stride );
}
