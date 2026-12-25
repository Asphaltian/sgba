namespace Emulotl;

public sealed class MicrophoneInput( int sampleRate )
{
	private const int Capacity = 4096;

	private readonly short[] _samples = new short[Capacity];
	private int _writePosition;
	private int _readPosition;
	private int _count;
	private float _time;
	private float _last;
	private bool _isOpen;

	public bool IsOpen
	{
		get { lock ( _samples ) return _isOpen; }
	}

	public void Open()
	{
		lock ( _samples )
		{
			_writePosition = 0;
			_readPosition = 0;
			_count = 0;
			_time = 0f;
			_last = 0f;
			_isOpen = true;
		}
	}

	public void Close()
	{
		lock ( _samples )
			_isOpen = false;
	}

	public int Read( Span<short> samples )
	{
		lock ( _samples )
		{
			int length = Math.Min( samples.Length, _count );
			for ( int i = 0; i < length; i++ )
			{
				samples[i] = _samples[_readPosition];
				_readPosition = (_readPosition + 1) % Capacity;
			}

			_count -= length;
			return length;
		}
	}

	public void Write( ReadOnlySpan<float> samples, float sourceRate )
	{
		lock ( _samples )
		{
			if ( !_isOpen )
				return;

			float step = sourceRate / sampleRate;
			foreach ( float sample in samples )
			{
				for ( ; _time < 1f; _time += step )
					Push( Quantize( _last + (sample - _last) * _time ) );

				_time -= 1f;
				_last = sample;
			}
		}
	}

	public void Write( ReadOnlySpan<short> samples )
	{
		lock ( _samples )
		{
			if ( !_isOpen )
				return;

			foreach ( short sample in samples )
				Push( sample );
		}
	}

	private void Push( short sample )
	{
		if ( _count >= Capacity )
			return;

		_samples[_writePosition] = sample;
		_writePosition = (_writePosition + 1) % Capacity;
		_count++;
	}

	private static short Quantize( float sample ) => (short)MathF.Round( Math.Clamp( sample, -1f, 1f ) * short.MaxValue );
}
