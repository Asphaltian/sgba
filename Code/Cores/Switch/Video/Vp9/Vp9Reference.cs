namespace Emulotl.Switch;

public sealed class Vp9Reference
{
	public const int PositionBits = 4;
	public const int PositionMask = (1 << PositionBits) - 1;
	public const int WholeStep = 1 << PositionBits;

	private const int ScaleBits = 14;
	private const int LargestReduction = 2;
	private const int LargestEnlargement = 16;

	private int _columnScale;
	private int _rowScale;

	public Vp9Picture Picture { get; private set; }
	public bool IsScaled { get; private set; }
	public Vp9Vector Step { get; private set; }

	public void Set( Vp9Picture picture, int width, int height )
	{
		Picture = IsUsable( picture, width, height ) ? picture : null;
		if ( Picture is null )
			return;

		_columnScale = (picture.Width << ScaleBits) / width;
		_rowScale = (picture.Height << ScaleBits) / height;
		IsScaled = picture.Width != width || picture.Height != height;
		Step = new Vp9Vector( (short)ScaleRow( WholeStep ), (short)ScaleColumn( WholeStep ) );
	}

	private static bool IsUsable( Vp9Picture picture, int width, int height ) => picture is not null
		&& width * LargestReduction >= picture.Width && height * LargestReduction >= picture.Height
		&& width <= picture.Width * LargestEnlargement && height <= picture.Height * LargestEnlargement;

	public int ScaleColumn( int value ) => (int)((long)value * _columnScale >> ScaleBits);

	public int ScaleRow( int value ) => (int)((long)value * _rowScale >> ScaleBits);
}
