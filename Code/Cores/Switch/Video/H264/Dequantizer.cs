namespace Emulotl.Switch;

public sealed class Dequantizer
{
	private const int SmallSize = 16;
	private const int LargeSize = 64;
	private const int Steps = 6;

	private static readonly byte[] ChromaQuantizers = [29, 30, 31, 32, 32, 33, 34, 34, 35, 35, 36, 36, 37, 37, 37, 38, 38, 38, 39, 39, 39, 39];
	private static readonly byte[][] SmallFactors = [[10, 16, 13], [11, 18, 14], [13, 20, 16], [14, 23, 18], [16, 25, 20], [18, 29, 23]];
	private static readonly byte[][] LargeFactors =
	[
		[20, 18, 32, 19, 25, 24],
		[22, 19, 35, 21, 28, 26],
		[26, 23, 42, 24, 33, 31],
		[28, 25, 45, 26, 35, 33],
		[32, 28, 51, 30, 40, 38],
		[36, 32, 58, 34, 46, 43],
	];

	private readonly int[] _small = new int[6 * Steps * SmallSize];
	private readonly int[] _large = new int[2 * Steps * LargeSize];

	public static int GetChroma( int quantizer )
	{
		quantizer = Math.Clamp( quantizer, 0, 51 );
		return quantizer < 30 ? quantizer : ChromaQuantizers[quantizer - 30];
	}

	public void Prepare( PictureParameters parameters )
	{
		for ( int i = 0; i < _small.Length; i++ )
		{
			int x = i & 3;
			int y = i >> 2 & 3;
			int factor = (x & y & 1) != 0 ? 1 : ((x | y) & 1) == 0 ? 0 : 2;
			int list = i / (Steps * SmallSize);
			_small[i] = SmallFactors[i / SmallSize % Steps][factor] * parameters.SmallScaling[list * SmallSize + (i & SmallSize - 1)];
		}

		for ( int i = 0; i < _large.Length; i++ )
		{
			int list = i / (Steps * LargeSize);
			_large[i] = LargeFactors[i / LargeSize % Steps][GetLargeFactor( i & 7, i >> 3 & 7 )] * parameters.LargeScaling[list * LargeSize + (i & LargeSize - 1)];
		}
	}

	private static int GetLargeFactor( int x, int y )
	{
		if ( (x & 3) == 0 && (y & 3) == 0 )
			return 0;
		if ( (x & y & 1) != 0 )
			return 1;
		if ( (x & 3) == 2 && (y & 3) == 2 )
			return 2;
		if ( (x & 3) != 0 && (y & 3) != 0 )
			return 5;
		return ((x | y) & 1) != 0 ? 3 : 4;
	}

	public int ScaleSmall( int level, int list, int quantizer, int position )
	{
		int value = level * _small[(list * Steps + quantizer % Steps) * SmallSize + position];
		int shift = quantizer / Steps - 4;
		return shift >= 0 ? value << shift : value + (1 << -shift - 1) >> -shift;
	}

	public int ScaleLarge( int level, int list, int quantizer, int position )
	{
		int value = level * _large[(list * Steps + quantizer % Steps) * LargeSize + position];
		int shift = quantizer / Steps - 6;
		return shift >= 0 ? value << shift : value + (1 << -shift - 1) >> -shift;
	}

	public int ScaleLumaConstant( int value, int quantizer )
	{
		value *= _small[quantizer % Steps * SmallSize];
		int shift = quantizer / Steps - 6;
		return shift >= 0 ? value << shift : value + (1 << -shift - 1) >> -shift;
	}

	public int ScaleChromaConstant( int value, int list, int quantizer )
		=> value * _small[(list * Steps + quantizer % Steps) * SmallSize] << quantizer / Steps >> 5;
}
