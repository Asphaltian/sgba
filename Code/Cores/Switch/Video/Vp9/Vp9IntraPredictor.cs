namespace Emulotl.Switch;

public sealed class Vp9IntraPredictor
{
	private const int LargestSize = 32;
	private const int Corner = LargestSize;
	private const int Above = Corner + 1;
	private const byte MissingAbove = 127;
	private const byte MissingLeft = 129;
	private const byte Middle = 128;

	private readonly byte[] _edge = new byte[Above + LargestSize * 2];
	private readonly byte[] _run = new byte[LargestSize * 3];

	private byte[] _plane;
	private int _start;
	private int _stride;
	private int _size;

	public void Predict( Vp9Mode mode, byte[] plane, int start, int stride, int size, bool hasAbove, bool hasLeft, bool hasRight, int columnsLeft, int rowsLeft )
	{
		_plane = plane;
		_start = start;
		_stride = stride;
		_size = size;
		LoadLeft( hasLeft, Math.Min( size, rowsLeft ) );
		LoadAbove( hasAbove, hasLeft, Math.Min( size == 4 && hasRight ? size * 2 : size, columnsLeft ) );
		switch ( mode )
		{
			case Vp9Mode.Flat:
				PredictFlat( hasAbove, hasLeft );
				break;
			case Vp9Mode.Vertical:
				for ( int y = 0; y < size; y++ )
					_edge.AsSpan( Above, size ).CopyTo( GetRow( y ) );
				break;
			case Vp9Mode.Horizontal:
				for ( int y = 0; y < size; y++ )
					GetRow( y ).Fill( _edge[Corner - 1 - y] );
				break;
			case Vp9Mode.DownLeft:
				PredictDownLeft();
				break;
			case Vp9Mode.DownRight:
				PredictDownRight();
				break;
			case Vp9Mode.VerticalRight:
				PredictVerticalRight();
				break;
			case Vp9Mode.HorizontalDown:
				PredictHorizontalDown();
				break;
			case Vp9Mode.HorizontalUp:
				PredictHorizontalUp();
				break;
			case Vp9Mode.VerticalLeft:
				PredictVerticalLeft();
				break;
			case Vp9Mode.Gradient:
				PredictGradient();
				break;
		}
	}

	private Span<byte> GetRow( int y ) => _plane.AsSpan( _start + y * _stride, _size );

	private void LoadLeft( bool isPresent, int count )
	{
		Span<byte> edge = _edge.AsSpan( Corner - _size, _size );
		if ( !isPresent )
		{
			edge.Fill( MissingLeft );
			return;
		}

		int position = _start - 1;
		for ( int i = 1; i <= count; i++, position += _stride )
			edge[^i] = _plane[position];
		edge[..(_size - count)].Fill( edge[^count] );
	}

	private void LoadAbove( bool isPresent, bool hasLeft, int count )
	{
		Span<byte> edge = _edge.AsSpan( Above, _size * 2 );
		if ( !isPresent )
		{
			_edge[Corner] = MissingAbove;
			edge.Fill( MissingAbove );
			return;
		}

		int position = _start - _stride;
		_edge[Corner] = hasLeft ? _plane[position - 1] : MissingLeft;
		_plane.AsSpan( position, count ).CopyTo( edge );
		edge[count..].Fill( edge[count - 1] );
	}

	private byte AverageTwo( int position ) => (byte)(_edge[position] + _edge[position + 1] + 1 >> 1);

	private byte AverageThree( int position ) => (byte)(_edge[position - 1] + _edge[position] * 2 + _edge[position + 1] + 2 >> 2);

	private void PredictFlat( bool hasAbove, bool hasLeft )
	{
		int sum = 0;
		int count = 0;
		if ( hasAbove )
		{
			foreach ( byte value in _edge.AsSpan( Above, _size ) )
				sum += value;
			count += _size;
		}

		if ( hasLeft )
		{
			foreach ( byte value in _edge.AsSpan( Corner - _size, _size ) )
				sum += value;
			count += _size;
		}

		byte average = count == 0 ? Middle : (byte)((sum + (count >> 1)) / count);
		for ( int y = 0; y < _size; y++ )
			GetRow( y ).Fill( average );
	}

	private void PredictGradient()
	{
		int corner = _edge[Corner];
		ReadOnlySpan<byte> above = _edge.AsSpan( Above, _size );
		for ( int y = 0; y < _size; y++ )
		{
			Span<byte> row = GetRow( y );
			int change = _edge[Corner - 1 - y] - corner;
			for ( int x = 0; x < row.Length; x++ )
				row[x] = (byte)Math.Clamp( above[x] + change, 0, byte.MaxValue );
		}
	}

	private void PredictDownLeft()
	{
		int last = _size * 2 - 2;
		for ( int i = 0; i < last; i++ )
			_run[i] = AverageThree( Above + 1 + i );
		_run[last] = _edge[Above + last + 1];
		for ( int y = 0; y < _size; y++ )
			_run.AsSpan( y, _size ).CopyTo( GetRow( y ) );
	}

	private void PredictVerticalLeft()
	{
		for ( int y = 0; y < _size; y++ )
		{
			Span<byte> row = GetRow( y );
			int position = Above + (y >> 1);
			for ( int x = 0; x < row.Length; x++ )
				row[x] = (y & 1) == 0 ? AverageTwo( position + x ) : AverageThree( position + x + 1 );
		}
	}

	private void PredictDownRight()
	{
		for ( int i = 0; i < _size * 2 - 1; i++ )
			_run[i] = AverageThree( Corner - _size + 1 + i );
		for ( int y = 0; y < _size; y++ )
			_run.AsSpan( _size - 1 - y, _size ).CopyTo( GetRow( y ) );
	}

	private void PredictVerticalRight()
	{
		Span<byte> first = GetRow( 0 );
		Span<byte> second = GetRow( 1 );
		for ( int x = 0; x < _size; x++ )
		{
			first[x] = AverageTwo( Corner + x );
			second[x] = AverageThree( Corner + x );
		}

		for ( int y = 2; y < _size; y++ )
		{
			Span<byte> row = GetRow( y );
			row[0] = AverageThree( Corner + 1 - y );
			GetRow( y - 2 )[..(_size - 1)].CopyTo( row[1..] );
		}
	}

	private void PredictHorizontalDown()
	{
		Span<byte> first = GetRow( 0 );
		for ( int x = 2; x < _size; x++ )
			first[x] = AverageThree( Corner + x - 1 );

		for ( int y = 0; y < _size; y++ )
		{
			Span<byte> row = GetRow( y );
			row[0] = AverageTwo( Corner - 1 - y );
			row[1] = AverageThree( Corner - y );
			if ( y > 0 )
				GetRow( y - 1 )[..(_size - 2)].CopyTo( row[2..] );
		}
	}

	private void PredictHorizontalUp()
	{
		byte last = _edge[Corner - _size];
		_run.AsSpan( 0, _size * 3 ).Fill( last );
		for ( int i = 0; i < _size - 1; i++ )
		{
			int position = Corner - 2 - i;
			_run[i * 2] = AverageTwo( position );
			_run[i * 2 + 1] = i == _size - 2 ? (byte)(_edge[position + 1] + last * 3 + 2 >> 2) : AverageThree( position );
		}

		for ( int y = 0; y < _size; y++ )
			_run.AsSpan( y * 2, _size ).CopyTo( GetRow( y ) );
	}
}
