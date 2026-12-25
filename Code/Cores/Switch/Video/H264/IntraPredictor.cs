using System.IO;

namespace Emulotl.Switch;

[Flags]
public enum IntraEdges
{
	None = 0,
	Left = 1,
	Top = 2,
	TopRight = 4,
	TopLeft = 8,
}

public sealed class IntraPredictor
{
	private const byte Middle = 128;
	private const int LargeBlock = 8;

	private readonly int[] _edge = new int[LargeBlock * 3 + 1];
	private readonly int[] _unfiltered = new int[LargeBlock * 3 + 1];

	public void PredictBlock( byte[] plane, int offset, int stride, int size, int mode, IntraEdges edges )
	{
		ReadEdge( plane, offset, stride, size, edges );
		if ( size == LargeBlock )
			FilterEdge( edges );

		if ( mode == 2 )
		{
			FillAverage( plane, offset, stride, size, edges );
			return;
		}

		IntraEdges needed = mode switch
		{
			0 or 3 or 7 => IntraEdges.Top,
			1 or 8 => IntraEdges.Left,
			_ => IntraEdges.Left | IntraEdges.Top | IntraEdges.TopLeft,
		};
		if ( (edges & needed) != needed )
			throw new InvalidDataException( "Invalid intra prediction" );

		for ( int y = 0; y < size; y++ )
		{
			Span<byte> row = plane.AsSpan( offset + y * stride, size );
			for ( int x = 0; x < row.Length; x++ )
				row[x] = (byte)Predict( mode, x, y, size );
		}
	}

	private void ReadEdge( byte[] plane, int offset, int stride, int size, IntraEdges edges )
	{
		int[] edge = _edge;
		int above = offset - stride;
		if ( (edges & IntraEdges.Left) != 0 )
		{
			for ( int i = 0; i < size; i++ )
				edge[size - 1 - i] = plane[offset - 1 + i * stride];
		}

		if ( (edges & IntraEdges.TopLeft) != 0 )
			edge[size] = plane[above - 1];
		if ( (edges & IntraEdges.Top) == 0 )
			return;

		for ( int i = 0; i < size; i++ )
			edge[size + 1 + i] = plane[above + i];
		for ( int i = size; i < size * 2; i++ )
			edge[size + 1 + i] = (edges & IntraEdges.TopRight) != 0 ? plane[above + i] : edge[size * 2];
	}

	private void FilterEdge( IntraEdges edges )
	{
		const int Corner = LargeBlock;
		const int Last = LargeBlock * 3;
		int[] source = _unfiltered;
		int[] edge = _edge;
		Array.Copy( edge, source, edge.Length );
		bool hasLeft = (edges & IntraEdges.Left) != 0;
		bool hasTop = (edges & IntraEdges.Top) != 0;
		bool hasCorner = (edges & IntraEdges.TopLeft) != 0;

		if ( hasLeft )
		{
			edge[0] = source[1] + 3 * source[0] + 2 >> 2;
			for ( int i = 1; i < Corner - 1; i++ )
				edge[i] = source[i - 1] + 2 * source[i] + source[i + 1] + 2 >> 2;
			edge[Corner - 1] = (hasCorner ? source[Corner] + 2 * source[Corner - 1] : 3 * source[Corner - 1]) + source[Corner - 2] + 2 >> 2;
		}

		if ( hasTop )
		{
			edge[Corner + 1] = (hasCorner ? source[Corner] + 2 * source[Corner + 1] : 3 * source[Corner + 1]) + source[Corner + 2] + 2 >> 2;
			for ( int i = Corner + 2; i < Last; i++ )
				edge[i] = source[i - 1] + 2 * source[i] + source[i + 1] + 2 >> 2;
			edge[Last] = source[Last - 1] + 3 * source[Last] + 2 >> 2;
		}

		if ( hasCorner && (hasLeft || hasTop) )
		{
			int before = hasLeft ? source[Corner - 1] : source[Corner];
			int after = hasTop ? source[Corner + 1] : source[Corner];
			edge[Corner] = before + 2 * source[Corner] + after + 2 >> 2;
		}
	}

	private void FillAverage( byte[] plane, int offset, int stride, int size, IntraEdges edges )
	{
		int sum = 0;
		int count = 0;
		if ( (edges & IntraEdges.Left) != 0 )
		{
			for ( int i = 0; i < size; i++ )
				sum += _edge[i];
			count += size;
		}

		if ( (edges & IntraEdges.Top) != 0 )
		{
			for ( int i = 0; i < size; i++ )
				sum += _edge[size + 1 + i];
			count += size;
		}

		Fill( plane, offset, stride, size, count == 0 ? Middle : (byte)((sum + count / 2) / count) );
	}

	private int Predict( int mode, int x, int y, int size )
	{
		int top = size + 1;
		int last = size - 1;
		switch ( mode )
		{
			case 0:
				return _edge[top + x];
			case 1:
				return _edge[last - y];
			case 3:
				return x + y == last * 2 ? _edge[top + last * 2] + 3 * _edge[top + last * 2 + 1] + 2 >> 2 : Smooth( top + x + y + 1 );
			case 4:
				return Smooth( size + x - y );
			case 5:
				int right = 2 * x - y;
				if ( right < -1 )
					return Smooth( last - y + 2 * x + 2 );
				return (right & 1) == 0 ? Average( size + x - (y >> 1) ) : right < 0 ? Smooth( size ) : Smooth( size + x - (y >> 1) );
			case 6:
				int down = 2 * y - x;
				if ( down < -1 )
					return Smooth( size + x - 2 * y - 1 );
				return (down & 1) == 0 ? Average( last - y + (x >> 1) ) : down < 0 ? Smooth( size ) : Smooth( size - y + (x >> 1) );
			case 7:
				return (y & 1) == 0 ? Average( top + x + (y >> 1) ) : Smooth( top + x + (y >> 1) + 1 );
			default:
				int up = x + 2 * y;
				int left = last - y - (x >> 1);
				if ( up > last * 2 - 1 )
					return _edge[0];
				if ( up == last * 2 - 1 )
					return _edge[1] + 3 * _edge[0] + 2 >> 2;
				return (up & 1) == 0 ? Average( left - 1 ) : Smooth( left - 1 );
		}
	}

	private int Average( int index ) => _edge[index] + _edge[index + 1] + 1 >> 1;

	private int Smooth( int index ) => _edge[index - 1] + 2 * _edge[index] + _edge[index + 1] + 2 >> 2;

	public static void PredictLuma( byte[] plane, int offset, int stride, int mode, IntraEdges edges )
	{
		switch ( mode )
		{
			case 0:
				CopyTop( plane, offset, stride, 16, edges );
				return;
			case 1:
				CopyLeft( plane, offset, stride, 16, edges );
				return;
			case 2:
				FillAverage( plane, offset, stride, 16, edges & IntraEdges.Left, edges & IntraEdges.Top );
				return;
			default:
				FillPlane( plane, offset, stride, 16, edges );
				return;
		}
	}

	public static void PredictChroma( byte[] plane, int offset, int stride, int mode, IntraEdges edges )
	{
		switch ( mode )
		{
			case 0:
				IntraEdges left = edges & IntraEdges.Left;
				IntraEdges top = edges & IntraEdges.Top;
				FillAverage( plane, offset, stride, 4, left, top );
				FillAverage( plane, offset + 4, stride, 4, top == 0 ? left : IntraEdges.None, top, 4 );
				FillAverage( plane, offset + 4 * stride, stride, 4, left, left == 0 ? top : IntraEdges.None, 0, 4 );
				FillAverage( plane, offset + 4 * stride + 4, stride, 4, left, top, 4, 4 );
				return;
			case 1:
				CopyLeft( plane, offset, stride, 8, edges );
				return;
			case 2:
				CopyTop( plane, offset, stride, 8, edges );
				return;
			default:
				FillPlane( plane, offset, stride, 8, edges );
				return;
		}
	}

	private static void Require( IntraEdges edges, IntraEdges needed )
	{
		if ( (edges & needed) != needed )
			throw new InvalidDataException( "Invalid intra prediction" );
	}

	private static void CopyTop( byte[] plane, int offset, int stride, int size, IntraEdges edges )
	{
		Require( edges, IntraEdges.Top );
		for ( int y = 0; y < size; y++ )
			plane.AsSpan( offset - stride, size ).CopyTo( plane.AsSpan( offset + y * stride, size ) );
	}

	private static void CopyLeft( byte[] plane, int offset, int stride, int size, IntraEdges edges )
	{
		Require( edges, IntraEdges.Left );
		for ( int y = 0; y < size; y++ )
			plane.AsSpan( offset + y * stride, size ).Fill( plane[offset + y * stride - 1] );
	}

	private static void FillAverage( byte[] plane, int offset, int stride, int size, IntraEdges left, IntraEdges top, int x = 0, int y = 0 )
	{
		int sum = 0;
		int count = 0;
		if ( left != 0 )
		{
			for ( int i = 0; i < size; i++ )
				sum += plane[offset - x - 1 + i * stride];
			count += size;
		}

		if ( top != 0 )
		{
			for ( int i = 0; i < size; i++ )
				sum += plane[offset - (y + 1) * stride + i];
			count += size;
		}

		Fill( plane, offset, stride, size, count == 0 ? Middle : (byte)((sum + count / 2) / count) );
	}

	private static void Fill( byte[] plane, int offset, int stride, int size, byte value )
	{
		for ( int y = 0; y < size; y++ )
			plane.AsSpan( offset + y * stride, size ).Fill( value );
	}

	private static void FillPlane( byte[] plane, int offset, int stride, int size, IntraEdges edges )
	{
		Require( edges, IntraEdges.Left | IntraEdges.Top | IntraEdges.TopLeft );
		int half = size / 2;
		int above = offset - stride;
		int horizontal = 0;
		int vertical = 0;
		for ( int i = 1; i <= half; i++ )
		{
			horizontal += i * (plane[above + half - 1 + i] - plane[above + half - 1 - i]);
			vertical += i * (plane[offset - 1 + (half - 1 + i) * stride] - plane[offset - 1 + (half - 1 - i) * stride]);
		}

		int scale = size == 16 ? 5 : 34;
		int stepX = scale * horizontal + 32 >> 6;
		int stepY = scale * vertical + 32 >> 6;
		int start = 16 * (plane[offset - 1 + (size - 1) * stride] + plane[above + size - 1]) + 16 - (half - 1) * (stepX + stepY);
		for ( int y = 0; y < size; y++ )
		{
			Span<byte> row = plane.AsSpan( offset + y * stride, size );
			int value = start + y * stepY;
			for ( int x = 0; x < row.Length; x++ )
			{
				row[x] = InverseTransform.Clip( value >> 5 );
				value += stepX;
			}
		}
	}
}
