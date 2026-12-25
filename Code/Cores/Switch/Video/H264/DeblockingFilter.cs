namespace Emulotl.Switch;

public sealed class DeblockingFilter
{
	private const int StrongEdge = 4;

	private static readonly byte[] Alphas =
	[
		0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 4, 4, 5, 6, 7, 8, 9, 10, 12, 13,
		15, 17, 20, 22, 25, 28, 32, 36, 40, 45, 50, 56, 63, 71, 80, 90, 101, 113, 127, 144, 162, 182, 203, 226, 255, 255,
	];

	private static readonly byte[] Betas =
	[
		0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2, 2, 2, 3, 3, 3, 3, 4, 4, 4,
		6, 6, 7, 7, 8, 8, 9, 9, 10, 10, 11, 11, 12, 12, 13, 13, 14, 14, 15, 15, 16, 16, 17, 17, 18, 18,
	];

	private static readonly byte[][] Limits =
	[
		[0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 2, 2, 2, 2, 3, 3, 3, 4, 4, 4, 5, 6, 6, 7, 8, 9, 10, 11, 13],
		[0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 2, 2, 2, 2, 3, 3, 3, 4, 4, 5, 5, 6, 7, 8, 8, 10, 11, 12, 13, 15, 17],
		[0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 2, 2, 2, 2, 3, 3, 3, 4, 4, 4, 5, 6, 6, 7, 8, 9, 10, 11, 13, 14, 16, 18, 20, 23, 25],
	];

	private readonly int[] _strengths = new int[4];

	private PictureParameters _parameters;
	private VideoPicture _picture;
	private MacroblockGrid _grid;

	public void Apply( PictureParameters parameters, VideoPicture picture, MacroblockGrid grid )
	{
		_parameters = parameters;
		_picture = picture;
		_grid = grid;
		for ( int macroblock = 0; macroblock < grid.Slices.Length; macroblock++ )
		{
			if ( grid.Slices[macroblock] < 0 || grid.DeblockingModes[macroblock] == 1 )
				continue;

			FilterEdges( macroblock, true );
			FilterEdges( macroblock, false );
		}
	}

	private void FilterEdges( int macroblock, bool isVertical )
	{
		int column = macroblock % _grid.Width;
		int line = macroblock / _grid.Width;
		bool isLarge = (_grid.Kinds[macroblock] & MacroblockKind.LargeTransform) != 0;
		bool isAtBorder = isVertical ? column == 0 : line == 0;
		int before = isAtBorder ? -1 : macroblock - (isVertical ? 1 : _grid.Width);
		if ( before >= 0 && (_grid.Slices[before] < 0 || _grid.DeblockingModes[macroblock] == 2 && _grid.Slices[before] != _grid.Slices[macroblock]) )
			before = -1;

		for ( int edge = before < 0 ? 1 : 0; edge < 4; edge++ )
		{
			if ( isLarge && (edge & 1) != 0 )
				continue;

			int other = edge == 0 ? before : macroblock;
			if ( !FindStrengths( macroblock, other, column, line, edge, isVertical ) )
				continue;

			FilterPlane( 0, macroblock, other, column, line, edge, isVertical );
			if ( _parameters.HasChroma && (edge & 1) == 0 )
			{
				FilterPlane( 1, macroblock, other, column, line, edge, isVertical );
				FilterPlane( 2, macroblock, other, column, line, edge, isVertical );
			}
		}
	}

	private bool FindStrengths( int macroblock, int other, int column, int line, int edge, bool isVertical )
	{
		if ( ((_grid.Kinds[macroblock] | _grid.Kinds[other]) & MacroblockKind.Intra) != 0 )
		{
			Array.Fill( _strengths, edge == 0 ? StrongEdge : 3 );
			return true;
		}

		int coded = _grid.CodedBlocks[macroblock];
		int otherCoded = _grid.CodedBlocks[other];
		bool hasAny = false;
		for ( int i = 0; i < 4; i++ )
		{
			int x = isVertical ? edge : i;
			int y = isVertical ? i : edge;
			int otherX = isVertical ? edge - 1 & 3 : i;
			int otherY = isVertical ? i : edge - 1 & 3;
			bool hasCoefficients = (coded >> y * 4 + x & 1 | otherCoded >> otherY * 4 + otherX & 1) != 0;
			int blockX = column * 4 + x;
			int blockY = line * 4 + y;
			int strength = hasCoefficients ? 2 : HasMotionEdge( blockX, blockY, isVertical ? blockX - 1 : blockX, isVertical ? blockY : blockY - 1 ) ? 1 : 0;
			_strengths[i] = strength;
			hasAny |= strength > 0;
		}

		return hasAny;
	}

	private bool HasMotionEdge( int x, int y, int otherX, int otherY )
	{
		int stride = _grid.Width * 4;
		int block = y * stride + x;
		int otherBlock = otherY * stride + otherX;
		int part = (y >> 1) * (stride >> 1) + (x >> 1);
		int otherPart = (otherY >> 1) * (stride >> 1) + (otherX >> 1);
		int first = GetSource( 0, part );
		int second = GetSource( 1, part );
		int otherFirst = GetSource( 0, otherPart );
		int otherSecond = GetSource( 1, otherPart );
		if ( !(first == otherFirst && second == otherSecond || first == otherSecond && second == otherFirst) )
			return true;

		if ( first == otherFirst && !IsFar( 0, block, 0, otherBlock, first ) && !IsFar( 1, block, 1, otherBlock, second ) )
			return false;
		return first != otherSecond || IsFar( 0, block, 1, otherBlock, first ) || IsFar( 1, block, 0, otherBlock, second );
	}

	private int GetSource( int list, int part ) => _picture.Indices[list][part] < 0 ? 0 : _picture.Sources[list][part];

	private bool IsFar( int list, int block, int otherList, int otherBlock, int source )
	{
		if ( source == 0 )
			return false;

		int vector = _picture.Vectors[list][block];
		int other = _picture.Vectors[otherList][otherBlock];
		return Math.Abs( (short)vector - (short)other ) >= 4 || Math.Abs( (vector >> 16) - (other >> 16) ) >= 4;
	}

	private int GetQuantizer( int plane, int macroblock )
	{
		int quantizer = _grid.Quantizers[macroblock];
		return plane == 0 ? quantizer : Dequantizer.GetChroma( quantizer + (plane == 1 ? _parameters.FirstChromaOffset : _parameters.SecondChromaOffset) );
	}

	private void FilterPlane( int plane, int macroblock, int other, int column, int line, int edge, bool isVertical )
	{
		int quantizer = GetQuantizer( plane, macroblock ) + GetQuantizer( plane, other ) + 1 >> 1;
		int index = Math.Clamp( quantizer + _grid.AlphaOffsets[macroblock], 0, 51 );
		int alpha = Alphas[index];
		int beta = Betas[Math.Clamp( quantizer + _grid.BetaOffsets[macroblock], 0, 51 )];
		if ( alpha == 0 || beta == 0 )
			return;

		bool isLuma = plane == 0;
		int size = isLuma ? 16 : 8;
		int stride = isLuma ? _picture.Width : _picture.Width / 2;
		int across = isVertical ? 1 : stride;
		int along = isVertical ? stride : 1;
		int offset = (line * stride + column) * size + edge * (size / 4) * across;
		byte[] pixels = _picture.Planes[plane];
		for ( int i = 0; i < 4; i++ )
		{
			int strength = _strengths[i];
			if ( strength == 0 )
				continue;

			int start = offset + i * (size / 4) * along;
			int limit = strength < StrongEdge ? Limits[strength - 1][index] : 0;
			for ( int step = 0; step < size / 4; step++ )
			{
				if ( isLuma )
					FilterLuma( pixels, start, across, alpha, beta, limit, strength == StrongEdge );
				else
					FilterChroma( pixels, start, across, alpha, beta, limit, strength == StrongEdge );
				start += along;
			}
		}
	}

	private static void FilterLuma( byte[] pixels, int offset, int step, int alpha, int beta, int limit, bool isStrong )
	{
		int p0 = pixels[offset - step];
		int p1 = pixels[offset - step * 2];
		int q0 = pixels[offset];
		int q1 = pixels[offset + step];
		if ( Math.Abs( p0 - q0 ) >= alpha || Math.Abs( p1 - p0 ) >= beta || Math.Abs( q1 - q0 ) >= beta )
			return;

		int p2 = pixels[offset - step * 3];
		int q2 = pixels[offset + step * 2];
		bool isSmoothBefore = Math.Abs( p2 - p0 ) < beta;
		bool isSmoothAfter = Math.Abs( q2 - q0 ) < beta;
		if ( isStrong )
		{
			bool isClose = Math.Abs( p0 - q0 ) < (alpha >> 2) + 2;
			if ( isClose && isSmoothBefore )
			{
				int p3 = pixels[offset - step * 4];
				pixels[offset - step] = (byte)(p2 + 2 * p1 + 2 * p0 + 2 * q0 + q1 + 4 >> 3);
				pixels[offset - step * 2] = (byte)(p2 + p1 + p0 + q0 + 2 >> 2);
				pixels[offset - step * 3] = (byte)(2 * p3 + 3 * p2 + p1 + p0 + q0 + 4 >> 3);
			}
			else
			{
				pixels[offset - step] = (byte)(2 * p1 + p0 + q1 + 2 >> 2);
			}

			if ( isClose && isSmoothAfter )
			{
				int q3 = pixels[offset + step * 3];
				pixels[offset] = (byte)(p1 + 2 * p0 + 2 * q0 + 2 * q1 + q2 + 4 >> 3);
				pixels[offset + step] = (byte)(p0 + q0 + q1 + q2 + 2 >> 2);
				pixels[offset + step * 2] = (byte)(2 * q3 + 3 * q2 + q1 + q0 + p0 + 4 >> 3);
			}
			else
			{
				pixels[offset] = (byte)(2 * q1 + q0 + p1 + 2 >> 2);
			}

			return;
		}

		int range = limit + (isSmoothBefore ? 1 : 0) + (isSmoothAfter ? 1 : 0);
		int change = Math.Clamp( (q0 - p0 << 2) + (p1 - q1) + 4 >> 3, -range, range );
		pixels[offset - step] = InverseTransform.Clip( p0 + change );
		pixels[offset] = InverseTransform.Clip( q0 - change );
		if ( isSmoothBefore )
			pixels[offset - step * 2] = (byte)(p1 + Math.Clamp( p2 + (p0 + q0 + 1 >> 1) - (p1 << 1) >> 1, -limit, limit ));
		if ( isSmoothAfter )
			pixels[offset + step] = (byte)(q1 + Math.Clamp( q2 + (p0 + q0 + 1 >> 1) - (q1 << 1) >> 1, -limit, limit ));
	}

	private static void FilterChroma( byte[] pixels, int offset, int step, int alpha, int beta, int limit, bool isStrong )
	{
		int p0 = pixels[offset - step];
		int p1 = pixels[offset - step * 2];
		int q0 = pixels[offset];
		int q1 = pixels[offset + step];
		if ( Math.Abs( p0 - q0 ) >= alpha || Math.Abs( p1 - p0 ) >= beta || Math.Abs( q1 - q0 ) >= beta )
			return;

		if ( isStrong )
		{
			pixels[offset - step] = (byte)(2 * p1 + p0 + q1 + 2 >> 2);
			pixels[offset] = (byte)(2 * q1 + q0 + p1 + 2 >> 2);
			return;
		}

		int change = Math.Clamp( (q0 - p0 << 2) + (p1 - q1) + 4 >> 3, -limit - 1, limit + 1 );
		pixels[offset - step] = InverseTransform.Clip( p0 + change );
		pixels[offset] = InverseTransform.Clip( q0 - change );
	}
}
