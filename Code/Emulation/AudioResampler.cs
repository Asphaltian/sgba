namespace Emulotl;

public sealed class AudioResampler
{
	private const int Resolution = 8192;
	private const int Width = 8;

	[SkipHotload] private static double[] _sincLut;

	private readonly double[] _lut = _sincLut ??= BuildSincLut();
	private readonly short[] _source;
	private readonly int _capacity;
	private readonly double _destinationRate;
	private int _available;
	private double _timestamp;

	public double SourceRate { get; set; }

	public AudioResampler( int capacity, double destinationRate )
	{
		_capacity = capacity;
		_source = new short[capacity * 2];
		_destinationRate = destinationRate;
	}

	public void Clear()
	{
		_available = 0;
		_timestamp = 0;
	}

	public void Write( short left, short right )
	{
		if ( _available == _capacity )
			return;

		_source[_available * 2] = left;
		_source[_available * 2 + 1] = right;
		_available++;
	}

	public int Process( Span<short> destination )
	{
		double timestep = SourceRate / _destinationRate;
		int written = 0;

		while ( _timestamp + Width < _available && written * 2 + 1 < destination.Length )
		{
			Interpolate( _timestamp, out destination[written * 2], out destination[written * 2 + 1] );
			_timestamp += timestep;
			written++;
		}

		if ( _timestamp > Width )
		{
			int drop = Math.Min( (int)(_timestamp - Width), _available );
			_available -= drop;
			_source.AsSpan( drop * 2, _available * 2 ).CopyTo( _source );
			_timestamp -= drop;
		}

		return written;
	}

	private void Interpolate( double time, out short left, out short right )
	{
		int x = (int)time;
		double offset = time - x;
		double sumLeft = 0;
		double sumRight = 0;

		for ( int i = Math.Max( 1 - Width, -x ); i <= Width; i++ )
		{
			double distance = Math.Abs( i - offset );
			if ( distance >= Width )
				continue;

			double weight = _lut[(int)(distance * Resolution)];
			int index = (x + i) * 2;
			if ( index >= _available * 2 )
				break;

			sumLeft += _source[index] * weight;
			sumRight += _source[index + 1] * weight;
		}

		left = (short)Math.Clamp( sumLeft, short.MinValue, short.MaxValue );
		right = (short)Math.Clamp( sumRight, short.MinValue, short.MaxValue );
	}

	private static double[] BuildSincLut()
	{
		var lut = new double[Resolution * Width];
		for ( int i = 0; i < lut.Length; i++ )
		{
			double t = i * (Math.PI / Resolution);
			double y = t / Width;
			double window = 0.21557895
				+ 0.41663158 * Math.Cos( y )
				+ 0.27723158 * Math.Cos( y * 2 )
				+ 0.083578947 * Math.Cos( y * 3 )
				+ 0.006947368 * Math.Cos( y * 4 );
			lut[i] = window * (t == 0 ? 1.0 : Math.Sin( t ) / t);
		}
		return lut;
	}
}
