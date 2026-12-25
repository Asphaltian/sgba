namespace Emulotl.Switch;

public sealed class InterPredictor
{
	private const int EdgeStride = 24;
	private const int BlockStride = 16;

	private readonly byte[] _edge = new byte[EdgeStride * EdgeStride];
	private readonly int[] _rows = new int[BlockStride * (BlockStride + 5)];
	private readonly byte[] _half = new byte[BlockStride * BlockStride];
	private readonly byte[] _second = new byte[BlockStride * BlockStride];

	public void PredictPlane( VideoPicture source, int plane, int x, int y, int width, int height, int vector, byte[] target, int offset, int stride )
	{
		if ( plane == 0 )
			PredictLuma( source, x, y, width, height, (short)vector, vector >> 16, target, offset, stride );
		else
			PredictChroma( source, plane, x, y, width, height, (short)vector, vector >> 16, target, offset, stride );
	}

	private void PredictLuma( VideoPicture source, int x, int y, int width, int height, int vectorX, int vectorY, byte[] target, int offset, int stride )
	{
		int partX = vectorX & 3;
		int partY = vectorY & 3;
		byte[] pixels = source.Planes[0];
		int from = Locate( ref pixels, source.Width, source.Height, x + (vectorX >> 2), y + (vectorY >> 2), width, height, 2, 3, out int pitch );

		if ( partX == 0 && partY == 0 )
		{
			for ( int row = 0; row < height; row++ )
				pixels.AsSpan( from + row * pitch, width ).CopyTo( target.AsSpan( offset + row * stride, width ) );
			return;
		}

		if ( partX == 2 && partY == 2 )
		{
			FilterCentre( pixels, from, pitch, width, height, target, offset, stride );
			return;
		}

		if ( partY == 0 || partX == 0 )
		{
			if ( partY == 0 )
				FilterRows( pixels, from, pitch, width, height, target, offset, stride );
			else
				FilterColumns( pixels, from, pitch, width, height, target, offset, stride );
			int part = partX | partY;
			if ( part != 2 )
				Average( target, offset, stride, pixels, part == 1 ? from : from + (partY == 0 ? 1 : pitch), pitch, width, height );
			return;
		}

		if ( partX == 2 || partY == 2 )
			FilterCentre( pixels, from, pitch, width, height, target, offset, stride );
		else
			FilterRows( pixels, partY == 3 ? from + pitch : from, pitch, width, height, target, offset, stride );

		if ( partX == 2 )
			FilterRows( pixels, partY == 3 ? from + pitch : from, pitch, width, height, _half, 0, BlockStride );
		else
			FilterColumns( pixels, partX == 3 ? from + 1 : from, pitch, width, height, _half, 0, BlockStride );
		Average( target, offset, stride, _half, 0, BlockStride, width, height );
	}

	private void PredictChroma( VideoPicture source, int plane, int x, int y, int width, int height, int vectorX, int vectorY, byte[] target, int offset, int stride )
	{
		int partX = vectorX & 7;
		int partY = vectorY & 7;
		byte[] pixels = source.Planes[plane];
		int from = Locate( ref pixels, source.Width / 2, source.Height / 2, x + (vectorX >> 3), y + (vectorY >> 3), width, height, 0, 1, out int pitch );
		int a = (8 - partX) * (8 - partY);
		int b = partX * (8 - partY);
		int c = (8 - partX) * partY;
		int d = partX * partY;
		for ( int row = 0; row < height; row++ )
		{
			ReadOnlySpan<byte> upper = pixels.AsSpan( from + row * pitch, width + 1 );
			ReadOnlySpan<byte> lower = pixels.AsSpan( from + (row + 1) * pitch, width + 1 );
			Span<byte> result = target.AsSpan( offset + row * stride, width );
			for ( int column = 0; column < result.Length; column++ )
				result[column] = (byte)(a * upper[column] + b * upper[column + 1] + c * lower[column] + d * lower[column + 1] + 32 >> 6);
		}
	}

	private int Locate( ref byte[] pixels, int planeWidth, int planeHeight, int x, int y, int width, int height, int before, int after, out int pitch )
	{
		if ( x >= before && y >= before && x + width + after <= planeWidth && y + height + after <= planeHeight )
		{
			pitch = planeWidth;
			return y * planeWidth + x;
		}

		int columns = width + before + after;
		for ( int row = 0; row < height + before + after; row++ )
		{
			int line = Math.Clamp( y - before + row, 0, planeHeight - 1 ) * planeWidth;
			for ( int column = 0; column < columns; column++ )
				_edge[row * EdgeStride + column] = pixels[line + Math.Clamp( x - before + column, 0, planeWidth - 1 )];
		}

		pixels = _edge;
		pitch = EdgeStride;
		return before * EdgeStride + before;
	}

	private static void FilterRows( byte[] pixels, int from, int pitch, int width, int height, byte[] target, int offset, int stride )
	{
		for ( int row = 0; row < height; row++ )
		{
			ReadOnlySpan<byte> line = pixels.AsSpan( from + row * pitch - 2, width + 5 );
			Span<byte> result = target.AsSpan( offset + row * stride, width );
			for ( int i = 0; i < result.Length; i++ )
				result[i] = InverseTransform.Clip( line[i] + line[i + 5] - 5 * (line[i + 1] + line[i + 4]) + 20 * (line[i + 2] + line[i + 3]) + 16 >> 5 );
		}
	}

	private static void FilterColumns( byte[] pixels, int from, int pitch, int width, int height, byte[] target, int offset, int stride )
	{
		for ( int row = 0; row < height; row++ )
		{
			int start = from + (row - 2) * pitch;
			ReadOnlySpan<byte> line0 = pixels.AsSpan( start, width );
			ReadOnlySpan<byte> line1 = pixels.AsSpan( start + pitch, width );
			ReadOnlySpan<byte> line2 = pixels.AsSpan( start + pitch * 2, width );
			ReadOnlySpan<byte> line3 = pixels.AsSpan( start + pitch * 3, width );
			ReadOnlySpan<byte> line4 = pixels.AsSpan( start + pitch * 4, width );
			ReadOnlySpan<byte> line5 = pixels.AsSpan( start + pitch * 5, width );
			Span<byte> result = target.AsSpan( offset + row * stride, width );
			for ( int i = 0; i < result.Length; i++ )
				result[i] = InverseTransform.Clip( line0[i] + line5[i] - 5 * (line1[i] + line4[i]) + 20 * (line2[i] + line3[i]) + 16 >> 5 );
		}
	}

	private void FilterCentre( byte[] pixels, int from, int pitch, int width, int height, byte[] target, int offset, int stride )
	{
		for ( int row = 0; row < height + 5; row++ )
		{
			ReadOnlySpan<byte> line = pixels.AsSpan( from + (row - 2) * pitch - 2, width + 5 );
			Span<int> result = _rows.AsSpan( row * BlockStride, width );
			for ( int i = 0; i < result.Length; i++ )
				result[i] = line[i] + line[i + 5] - 5 * (line[i + 1] + line[i + 4]) + 20 * (line[i + 2] + line[i + 3]);
		}

		for ( int row = 0; row < height; row++ )
		{
			ReadOnlySpan<int> lines = _rows.AsSpan( row * BlockStride, BlockStride * 5 + width );
			Span<byte> result = target.AsSpan( offset + row * stride, width );
			for ( int i = 0; i < result.Length; i++ )
			{
				int outer = lines[i] + lines[i + BlockStride * 5];
				int middle = lines[i + BlockStride] + lines[i + BlockStride * 4];
				int inner = lines[i + BlockStride * 2] + lines[i + BlockStride * 3];
				result[i] = InverseTransform.Clip( outer - 5 * middle + 20 * inner + 512 >> 10 );
			}
		}
	}

	private static void Average( byte[] target, int offset, int stride, byte[] other, int from, int pitch, int width, int height )
	{
		for ( int row = 0; row < height; row++ )
		{
			ReadOnlySpan<byte> line = other.AsSpan( from + row * pitch, width );
			Span<byte> result = target.AsSpan( offset + row * stride, width );
			for ( int i = 0; i < result.Length; i++ )
				result[i] = (byte)(result[i] + line[i] + 1 >> 1);
		}
	}

	public void PredictBoth( VideoPicture first, VideoPicture second, int plane, int x, int y, int width, int height,
		int firstVector, int secondVector, byte[] target, int offset, int stride )
	{
		PredictPlane( first, plane, x, y, width, height, firstVector, target, offset, stride );
		PredictPlane( second, plane, x, y, width, height, secondVector, _second, 0, BlockStride );
	}

	public void AverageSecond( int width, int height, byte[] target, int offset, int stride ) => Average( target, offset, stride, _second, 0, BlockStride, width, height );

	public void BlendSecond( int width, int height, PredictionWeight first, PredictionWeight second, int bits, byte[] target, int offset, int stride )
	{
		int round = 1 << bits;
		int added = first.Offset + second.Offset + 1 >> 1;
		for ( int row = 0; row < height; row++ )
		{
			ReadOnlySpan<byte> line = _second.AsSpan( row * BlockStride, width );
			Span<byte> result = target.AsSpan( offset + row * stride, width );
			for ( int i = 0; i < result.Length; i++ )
				result[i] = InverseTransform.Clip( (result[i] * first.Scale + line[i] * second.Scale + round >> bits + 1) + added );
		}
	}

	public static void Scale( int width, int height, PredictionWeight weight, int bits, byte[] target, int offset, int stride )
	{
		int round = bits > 0 ? 1 << bits - 1 : 0;
		for ( int row = 0; row < height; row++ )
		{
			Span<byte> result = target.AsSpan( offset + row * stride, width );
			for ( int i = 0; i < result.Length; i++ )
				result[i] = InverseTransform.Clip( (result[i] * weight.Scale + round >> bits) + weight.Offset );
		}
	}
}
