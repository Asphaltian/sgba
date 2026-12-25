namespace Emulotl;

public sealed class FramePacer( double frameTime, int samplesPerFrame )
{
	private const double LateFrames = 3;
	private const double ReserveFrames = 3;
	private const double ShortFrames = 1;
	private const double RateLimit = 0.005;
	private const double PhaseGain = 0.1;
	private const int RefillFrames = 6;

	private double _due;
	private double _lastPoll;
	private double _interval;
	private int _refill;
	private bool _isArmed = true;

	public bool IsRefilling => _refill > 0;

	public void Reset()
	{
		_due = 0;
		_lastPoll = 0;
		_interval = 0;
		_refill = 0;
		_isArmed = true;
	}

	public bool IsDue( double now )
	{
		_interval = _lastPoll > 0 ? Math.Min( now - _lastPoll, frameTime ) : 0;
		_lastPoll = now;
		return _due <= 0 || now + _interval * 0.5 >= _due;
	}

	public void Advance( double now, int queuedSamples )
	{
		double error = now + _interval * 0.5 - _due;
		if ( _due <= 0 || error > frameTime * LateFrames )
		{
			_due = now + frameTime;
			return;
		}

		double reserve = (double)queuedSamples / samplesPerFrame / ReserveFrames - 1;
		_due += frameTime * (1 + Math.Clamp( reserve, -1, 1 ) * RateLimit);
		if ( error < _interval )
			_due += (error - _interval * 0.5) * PhaseGain;
	}

	public void WatchReserve( int queuedSamples )
	{
		double reserve = (double)queuedSamples / samplesPerFrame;
		if ( reserve >= ReserveFrames )
			_refill = 0;
		if ( reserve >= ShortFrames )
		{
			_isArmed = true;
			return;
		}

		if ( !_isArmed )
			return;

		_isArmed = false;
		_refill = RefillFrames;
	}

	public void CountRefill() => _refill--;
}
