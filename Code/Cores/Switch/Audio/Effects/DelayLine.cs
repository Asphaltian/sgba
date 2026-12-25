namespace Emulotl.Switch;

public sealed class DelayLine
{
	private const int MaximumLength = 1 << 21;

	private readonly float[] _samples;
	private readonly int _rate;
	private int _at;
	private int _last;

	public int Capacity { get; }
	public int Length { get; private set; }

	public DelayLine( int rate, float maximumTime )
	{
		_rate = rate;
		Capacity = Math.Min( CountSamples( rate, maximumTime ), MaximumLength );
		_samples = new float[Capacity + 1];
		SetTime( maximumTime );
	}

	public static int CountSamples( int rate, float time ) => (int)MathF.Round( rate * MathF.Max( time, 0f ) );

	public void SetTime( float time )
	{
		Length = Math.Min( Capacity, CountSamples( _rate, time ) );
		_last = Math.Max( Length - 1, 0 );
		_at = 0;
	}

	public float Read() => _samples[_at];

	public float Update( float value )
	{
		float output = _samples[_at];
		_samples[_at++] = value;
		if ( _at >= _last )
			_at = 0;
		return output;
	}

	public float Diffuse( float value, float amount )
	{
		float input = value - amount * _samples[_at];
		return Update( input ) + input * amount;
	}

	public float ReadBack( int distance )
	{
		int at = _at - distance;
		if ( at < 0 )
			at += Length;
		return _samples[Math.Max( at, 0 )];
	}
}
