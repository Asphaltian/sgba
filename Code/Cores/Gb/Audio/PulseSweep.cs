namespace Emulotl.Gb;

public sealed class PulseSweep( Gb gb, GbAudio audio, PulseChannel pulse )
{
	private const int MaxPeriod = 0x7FF;
	private const int Downwards = 8;

	private int _countdown;
	private int _calculation;
	private int _reload;
	private int _hold;
	private int _step;
	private int _completedStep;
	private int _shadow;
	private bool _isUnshifted;
	private bool _isInstant;

	private byte Control => gb.Io[Register.NR10];
	private int Shift => Control & 7;
	private bool IsDownwards => (Control & Downwards) != 0;

	public bool IsBusy => _calculation != 0 || _hold != 0 || _reload != 0;

	public void Clear()
	{
		_countdown = _calculation = _reload = _hold = _step = _completedStep = _shadow = 0;
		_isUnshifted = _isInstant = false;
	}

	public void Run( int cycles )
	{
		int left = cycles / 2;
		if ( (cycles & 1) != 0 && audio.HalfClock == 0 )
			left++;

		if ( _reload > left )
		{
			_reload -= left;
			left = 0;
		}
		else
		{
			if ( _reload != 0 && _calculation == 0 && _isInstant )
				Finish( cycles );
			_isInstant = false;
			left -= _reload;
			_reload = 0;
		}

		if ( _calculation != 0 && (Shift != 0 || _isUnshifted) )
		{
			_calculation = Math.Max( _calculation - left, 0 );
			if ( _calculation == 0 )
				Finish( cycles );
		}

		_hold = Math.Max( _hold - cycles, 0 );
	}

	public void Tick()
	{
		_countdown = _countdown + 1 & 7;
		Recalculate();
	}

	public void Restart( bool wasActive )
	{
		_isInstant = false;
		_shadow = _completedStep = _step = 0;
		if ( Shift != 0 )
		{
			_calculation = Shift;
			_reload = !gb.IsColor && audio.HalfClock == 0 ? 3 : 2;
			if ( !wasActive )
				_reload++;
			_isUnshifted = false;
			_step = pulse.Period >> Shift;
		}

		_hold = 2 - audio.HalfClock + (gb.IsColor ? 2 : 0);
		_countdown = Control >> 4 & 7 ^ 7;
	}

	public void Write( byte value )
	{
		if ( _calculation != 0 || _reload != 0 )
			Disturb( value );

		bool wasDownwards = IsDownwards || !gb.IsColor;
		gb.Io[Register.NR10] = value;
		if ( _shadow + _completedStep + (wasDownwards ? 1 : 0) > MaxPeriod && !IsDownwards )
			pulse.Stop();
		Recalculate();
	}

	public void DoSavestate( Savestate file )
	{
		file.Var( ref _countdown );
		file.Var( ref _calculation );
		file.Var( ref _reload );
		file.Var( ref _hold );
		file.Var( ref _step );
		file.Var( ref _completedStep );
		file.Var( ref _shadow );
		file.Var( ref _isUnshifted );
		file.Var( ref _isInstant );
	}

	private void Finish( int cycles )
	{
		if ( _hold == 0 )
			_shadow = pulse.Period;
		if ( IsDownwards )
			_step ^= MaxPeriod;
		else if ( _shadow + _step > MaxPeriod )
			pulse.Stop( -cycles );
		_completedStep = _step;
	}

	private void Recalculate()
	{
		if ( (Control & 0x70) == 0 || _countdown != 7 )
			return;

		if ( Shift != 0 )
			pulse.Period = (ushort)(_step + _shadow + (IsDownwards ? 1 : 0) & MaxPeriod);
		if ( _hold == 0 )
			_step = pulse.Period >> Shift;

		_calculation = Shift;
		_reload = !gb.IsDoubleSpeed && gb.Timer.IsResettingDivider ? 1 : 1 + audio.HalfClock;
		_isUnshifted = Shift == 0;
		_countdown = Control >> 4 & 7 ^ 7;
		_isInstant |= _calculation == 0;
	}

	private void Disturb( byte value )
	{
		if ( gb.IsColor )
		{
			DisturbColor( value );
			return;
		}

		if ( _reload > 1 || _reload == 1 && audio.HalfClock == 0 || _calculation == 0 || Shift != 0 || audio.HalfClock == 0 )
			return;

		_calculation--;
		if ( _calculation > 1 )
			return;

		_calculation = 0;
		Finish( 0 );
	}

	private void DisturbColor( byte value )
	{
		if ( _reload == 2 )
		{
			_calculation = value & 7;
			if ( _calculation == 0 )
				_reload = 0;
		}

		if ( (value & 7) != 0 && Shift == 0 && audio.HalfClock == 0 && _calculation > 1 )
			_calculation--;
	}
}
