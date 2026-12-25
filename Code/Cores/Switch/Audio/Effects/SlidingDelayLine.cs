namespace Emulotl.Switch;

public sealed class SlidingDelayLine
{
	private readonly float[] _samples;
	private readonly int _rate;
	private int _readAt;
	private int _writeAt;

	public int Capacity { get; }
	public int Length { get; private set; }

	public SlidingDelayLine( int rate, float maximumTime )
	{
		_rate = rate;
		Capacity = DelayLine.CountSamples( rate, maximumTime );
		_samples = new float[Capacity + 1];
		SetTime( maximumTime );
	}

	public void SetTime( float time )
	{
		int length = DelayLine.CountSamples( _rate, time );
		if ( length > Capacity )
			return;

		Length = length;
		_writeAt = (_readAt + length) % (Capacity + 1);
	}

	public float Read() => _samples[_readAt];

	public float Update( float value )
	{
		_samples[_writeAt++] = value;
		float output = _samples[_readAt++];
		if ( _readAt >= Capacity )
			_readAt = 0;
		if ( _writeAt >= Capacity )
			_writeAt = 0;
		return output;
	}

	public float Diffuse( float value, float amount )
	{
		float input = value - amount * _samples[_readAt];
		return Update( input ) + input * amount;
	}

	public float ReadBack( int distance )
	{
		int at = _writeAt - distance;
		if ( at < 0 )
			at += Capacity + 1;
		return _samples[Math.Max( at, 0 )];
	}
}
