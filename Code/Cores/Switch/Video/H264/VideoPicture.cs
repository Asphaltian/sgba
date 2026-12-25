namespace Emulotl.Switch;

public sealed class VideoPicture
{
	private static int _created;

	public readonly int Width;
	public readonly int Height;
	public readonly byte[][] Planes;
	public readonly int[][] Vectors;
	public readonly sbyte[][] Indices;
	public readonly int[][] Sources;

	public int Serial { get; private set; }

	public VideoPicture( int width, int height )
	{
		Width = width;
		Height = height;
		Planes = [new byte[width * height], new byte[width * height / 4], new byte[width * height / 4]];
		Vectors = [new int[width * height / 16], new int[width * height / 16]];
		Indices = [new sbyte[width * height / 64], new sbyte[width * height / 64]];
		Sources = [new int[width * height / 64], new int[width * height / 64]];
	}

	public VideoPlane GetPlane( int plane ) => plane == 0
		? new VideoPlane( Planes[0], Width, Height, Width )
		: new VideoPlane( Planes[plane], Width / 2, Height / 2, Width / 2 );

	public void Begin()
	{
		Serial = ++_created;
		foreach ( sbyte[] indices in Indices )
			Array.Fill( indices, (sbyte)-1 );
		foreach ( int[] vectors in Vectors )
			Array.Clear( vectors );
	}
}
