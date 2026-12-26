namespace Emulotl.Switch;

public sealed class SilkResampler
{
	private const int BatchMilliseconds = 10;
	private const int LongestDelay = 16;
	private const int UpsampledTaps = 8;
	private const int LongestFilter = 36;
	private const int LongestBatch = 16 * BatchMilliseconds;

	private static readonly byte[] _delays =
	[
		4, 0, 2, 0, 0,
		0, 9, 4, 7, 4,
		0, 3, 12, 7, 7,
	];

	private readonly int[] _state = new int[6];
	private readonly short[] _delayed = new short[LongestDelay];
	private readonly int[] _buffer = new int[2 * LongestBatch + LongestFilter];

	private int _from;
	private int _to;
	private int _delay;
	private int _step;
	private int _phases;
	private int _taps;
	private int _length;
	private short[] _filter;

	public void Reset()
	{
		Array.Clear( _state );
		Array.Clear( _buffer );
		Array.Clear( _delayed );
		_length = 0;
		_from = 0;
		_to = 0;
	}

	public void Begin( int from, int to )
	{
		if ( _from == from && _to == to )
			return;

		Reset();
		_from = from;
		_to = to;
		_delay = _delays[(from / 4 - 2) * 5 + to switch { 8 => 0, 12 => 1, 16 => 2, 24 => 3, _ => 4 }];
		(_filter, _phases, _taps) = (from, to) switch
		{
			(16, 12) => (SilkResamplerTables.ThreeQuarters, 3, 18),
			(12, 8) => (SilkResamplerTables.TwoThirds, 2, 18),
			(16, 8) => (SilkResamplerTables.Half, 1, 24),
			_ => (null, 0, UpsampledTaps),
		};

		int scale = to > from ? 1 : 0;
		_step = (from << 14 + scale) / to << 2;
		while ( SilkMath.Multiply( _step, to ) < from << scale )
			_step++;
	}

	public void CopyFrom( SilkResampler other )
	{
		Begin( other._from, other._to );
		other._state.CopyTo( _state, 0 );
		other._buffer.CopyTo( _buffer, 0 );
		other._delayed.CopyTo( _delayed, 0 );
		_length = other._length;
	}

	public void Convert( ReadOnlySpan<short> source, Span<short> target )
	{
		int first = _from - _delay;
		source[..first].CopyTo( _delayed.AsSpan( _delay ) );
		ConvertPart( _delayed.AsSpan( 0, _from ), target );
		ConvertPart( source.Slice( first, source.Length - _from ), target[_to..] );
		source[^_delay..].CopyTo( _delayed );
	}

	private void ConvertPart( ReadOnlySpan<short> source, Span<short> target )
	{
		if ( _to == _from )
		{
			source.CopyTo( target );
			return;
		}

		if ( _to == 2 * _from )
		{
			for ( int i = 0; i < source.Length; i++ )
				(target[2 * i], target[2 * i + 1]) = Double( source[i] );
			return;
		}

		while ( !source.IsEmpty )
		{
			ReadOnlySpan<short> batch = source[..Math.Min( source.Length, _from * BatchMilliseconds )];
			int count = _filter == null ? ConvertUp( batch, target ) : ConvertDown( batch, target );
			source = source[batch.Length..];
			target = target[count..];
		}
	}

	private int ConvertUp( ReadOnlySpan<short> source, Span<short> target )
	{
		Span<int> buffer = Extend( 2 * source.Length );
		for ( int i = 0; i < source.Length; i++ )
			(buffer[_taps + 2 * i], buffer[_taps + 2 * i + 1]) = Double( source[i] );

		int count = 0;
		short[] table = SilkResamplerTables.Interpolation;
		for ( int position = 0; position < source.Length << 17; position += _step )
		{
			ReadOnlySpan<int> part = buffer[(position >> 16)..];
			int row = (position & 0xFFFF) * 12 >> 16;
			int sum = 0;
			for ( int i = 0; i < 4; i++ )
				sum += part[i] * table[row * 4 + i] + part[7 - i] * table[(11 - row) * 4 + i];
			target[count++] = SilkMath.Clip( SilkMath.Round( sum, 15 ) );
		}

		return count;
	}

	private int ConvertDown( ReadOnlySpan<short> source, Span<short> target )
	{
		Span<int> buffer = Extend( source.Length );
		for ( int i = 0; i < source.Length; i++ )
		{
			int value = _state[0] + (source[i] << 8);
			buffer[_taps + i] = value;
			value <<= 2;
			_state[0] = _state[1] + SilkMath.MultiplyHalf( value, _filter[0] );
			_state[1] = SilkMath.MultiplyHalf( value, _filter[1] );
		}

		int count = 0;
		int half = _taps / 2;
		for ( int position = 0; position < source.Length << 16; position += _step )
		{
			ReadOnlySpan<int> part = buffer.Slice( position >> 16, _taps );
			int phase = (position & 0xFFFF) * _phases >> 16;
			ReadOnlySpan<short> rising = _filter.AsSpan( 2 + phase * half, half );
			ReadOnlySpan<short> falling = _filter.AsSpan( 2 + (_phases - 1 - phase) * half, half );
			int sum = 0;
			for ( int i = 0; i < half; i++ )
				sum += SilkMath.MultiplyHalf( part[i], rising[i] ) + SilkMath.MultiplyHalf( part[_taps - 1 - i], falling[i] );
			target[count++] = SilkMath.Clip( SilkMath.Round( sum, 6 ) );
		}

		return count;
	}

	private Span<int> Extend( int length )
	{
		_buffer.AsSpan( _length, _taps ).CopyTo( _buffer );
		_length = length;
		return _buffer.AsSpan( 0, _taps + length );
	}

	private (short First, short Second) Double( short sample )
	{
		int value = sample << 10;
		int first = Pass( Pass( value, 0, 1746 ), 1, 14986 );
		int second = Pass( Pass( value, 3, 6854 ), 4, 25769 );
		return (SilkMath.Clip( SilkMath.Round( Pass( first, 2, 39083 ), 10 ) ), SilkMath.Clip( SilkMath.Round( Pass( second, 5, 55542 ), 10 ) ));
	}

	private int Pass( int value, int index, int factor )
	{
		int change = SilkMath.Multiply( value - _state[index], factor );
		int result = _state[index] + change;
		_state[index] = value + change;
		return result;
	}
}
