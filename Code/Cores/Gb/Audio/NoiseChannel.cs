namespace Emulotl.Gb;

public sealed partial class NoiseChannel( Gb gb, GbAudio audio )
{
	private const int Index = 3;
	private const int CounterMask = 0x3FFF;
	private const int DelayedStart = 6;
	private const ushort StuckRegister = 0x55;

	private static readonly byte[] ColorReloads = [2, 1, 0, 3];
	private static readonly byte[] Reloads = [2, 1, 4, 3];

	private ushort _shifter;
	private bool _isNarrow;
	private int _countdown;
	private int _counter;
	private byte _alignment;
	private bool _isHigh;
	private bool _hasStepped;
	private bool _hasJustReloaded;
	private int _startDelay;
	private bool _isCounting;
	private bool _isCountingBehind;
	private bool _hasShiftedNarrow;
	private bool _wasBit7High;
	private bool _hasStartedMuted;
	private bool _feedback;

	public VolumeEnvelope Envelope { get; } = new();
	public LengthCounter Length { get; } = new( 64 );
	public bool IsActive;

	public int StartDelay => _startDelay;

	private byte Control => gb.Io[Register.NR42];
	private byte Clock => gb.Io[Register.NR43];
	private int HighBits => _isNarrow ? 0x4040 : 0x4000;
	private bool Feedback => ((_shifter ^ _shifter >> 1) & 1) == 0;

	public void Clear()
	{
		_shifter = 0;
		_countdown = _counter = _alignment = 0;
		_startDelay = 0;
		_isNarrow = _isHigh = _hasStepped = _hasJustReloaded = _isCounting = _isCountingBehind = false;
		_hasShiftedNarrow = _wasBit7High = _hasStartedMuted = _feedback = false;
		IsActive = false;
		Envelope.Clear();
		Length.Clear();
	}

	public void Align( int cycles )
	{
		_alignment += (byte)cycles;
		if ( _startDelay != 0 )
			_startDelay -= cycles;
	}

	public void Run( int cycles )
	{
		if ( !_isCounting && !_isCountingBehind )
			return;

		int divisor = DivisorOf( Clock );
		if ( _countdown == 0 )
			_countdown = divisor;

		int left = cycles;
		while ( left >= _countdown )
		{
			left -= _countdown;
			_countdown = divisor;
			StepCounter( cycles - left );
		}

		_countdown -= left;
		_hasJustReloaded = left == 0;
	}

	public void WriteEnvelope( byte value )
	{
		if ( (value & 0xF8) == 0 )
		{
			if ( IsActive && (Clock & 7) != 0 )
			{
				if ( _countdown <= 2 )
					_counter++;
				_isCountingBehind = false;
			}

			_isCountingBehind &= gb.IsColor;
			gb.Io[Register.NR42] = value;
			Stop();
			_isCounting = false;
		}
		else if ( IsActive )
		{
			Envelope.Rewrite( Control, value, gb.IsColor );
			UpdateSample( 0 );
		}
	}

	public void WriteClock( byte value )
	{
		if ( _hasJustReloaded )
		{
			int divisor = DivisorOf( value );
			_countdown = divisor + (divisor == 2 ? 0 : (gb.IsColor ? ColorReloads : Reloads)[_alignment & 3]);
		}

		if ( !gb.IsColor )
		{
			if ( _hasJustReloaded )
				StepOnReload( value );
			ChangeClock( 0xFF );
		}

		ChangeClock( value );
	}

	public void WriteTrigger( byte value )
	{
		if ( (value & 0x80) == 0 )
			return;

		Envelope.Unlock();
		if ( !gb.IsColor && (_alignment & 3) != 0 )
			_startDelay = DelayedStart;
		else
			Trigger();
	}

	public void TickEnvelope()
	{
		if ( Envelope.Tick( Control ) && IsActive )
			audio.UpdateSample( Index, (_shifter & 1) != 0 ? Envelope.Volume : (byte)0, 0 );
	}

	public void PrepareEnvelope()
	{
		if ( IsActive )
			Envelope.Prepare( Control );
	}

	public void Stop()
	{
		IsActive = false;
		audio.UpdateSample( Index, 0, 0 );
	}

	public void DoSavestate( Savestate file )
	{
		file.Var( ref _shifter );
		file.Var( ref _isNarrow );
		file.Var( ref _countdown );
		file.Var( ref _counter );
		file.Var( ref _alignment );
		file.Var( ref _isHigh );
		file.Var( ref _hasStepped );
		file.Var( ref _hasJustReloaded );
		file.Var( ref _startDelay );
		file.Var( ref _isCounting );
		file.Var( ref _isCountingBehind );
		file.Var( ref _hasShiftedNarrow );
		file.Var( ref _wasBit7High );
		file.Var( ref _hasStartedMuted );
		file.Var( ref _feedback );
		file.Var( ref IsActive );
		Envelope.DoSavestate( file );
		Length.DoSavestate( file );
	}

	private static int DivisorOf( byte clock ) => Math.Max( (clock & 7) << 2, 2 );

	private void StepCounter( int offset )
	{
		int mask = 1 << (Clock >> 4);
		bool wasHigh = (_counter & mask) != 0;
		_counter = _counter + 1 & CounterMask;
		_hasStepped = true;
		bool isHigh = (_counter & mask) != 0;
		if ( !IsActive || wasHigh == isHigh )
			return;

		if ( isHigh )
			ClockShifter( offset );
		else if ( !gb.IsColor )
			_feedback = Feedback;
	}

	private void Trigger()
	{
		PrepareStart();
		Envelope.Start( Control );
		_isHigh = false;
		_hasStepped = (_alignment & 3) == 2;
		if ( (Control & 0xF8) != 0 )
		{
			IsActive = true;
			audio.UpdateSample( Index, 0, 0 );
		}

		Length.Restart();
	}

	private void PrepareStart()
	{
		_feedback &= gb.IsColor;
		_isCounting = (Control & 0xF8) != 0;
		bool hadStartedMuted = _hasStartedMuted;
		bool wasCountingBehind = _isCountingBehind;
		_hasStartedMuted = !_isCounting;
		_isCountingBehind = true;

		int divisor = Clock & 7;
		int phase = _alignment & 3;
		bool stepsNow = false;
		bool hasSkipped = false;
		if ( divisor > 1 && _countdown == 1 )
		{
			_counter = _counter + 1 & CounterMask;
		}
		else if ( _countdown == 2 && phase == 0 && IsActive )
		{
			if ( divisor == 0 )
			{
				divisor = 8;
			}
			else if ( divisor == 1 )
			{
				hasSkipped = !_hasStepped;
				int mask = 1 << (Clock >> 4);
				bool wasHigh = (_counter & mask) != 0;
				_counter = _counter + 1 & CounterMask;
				stepsNow = !wasHigh && (_counter & mask) != 0;
			}
		}

		int countdown = divisor * 4 + 6 + AlignStart( divisor, phase, wasCountingBehind );
		if ( divisor > 1 )
		{
			if ( !_isCounting && phase == 0 )
				countdown += 4;
		}
		else if ( wasCountingBehind && !IsActive && phase == 0 )
		{
			countdown += divisor == 1 ? -4 : hadStartedMuted ? 28 : 0;
		}

		_countdown = hasSkipped ? countdown - 4 : countdown;
		_shifter = divisor == 0 && IsActive && phase == 3 ? StuckRegister : (ushort)0;
		if ( stepsNow )
			StepShifter();
	}

	private int AlignStart( int divisor, int phase, bool wasCountingBehind )
	{
		bool isRestart = divisor == 1 && IsActive;
		return phase switch
		{
			0 when divisor > 1 => -4,
			0 => isRestart && Clock >> 4 == 0 ? -4 : 0,
			2 => divisor == 0 ? 0 : -2,
			_ when divisor == 0 => gb.IsColor && wasCountingBehind ? -1 : 1,
			3 => divisor == 1 && !IsActive ? 1 : -3,
			_ => isRestart ? -5 : -1
		};
	}

	private void ClockShifter( int offset ) => Shift( gb.IsColor ? Feedback : _feedback, offset );

	private void StepShifter() => Shift( Feedback, 0 );

	private void Shift( bool highBit, int offset )
	{
		_wasBit7High = (_shifter & 0x80) != 0;
		int shifted = _shifter >> 1;
		_shifter = (ushort)(highBit ? shifted | HighBits : shifted & ~HighBits);
		Emit( offset );
		_hasShiftedNarrow = _isNarrow;
	}

	private void Emit( int offset )
	{
		_isHigh = (_shifter & 1) != 0;
		if ( IsActive )
			UpdateSample( offset );
	}

	private void UpdateSample( int offset ) => audio.UpdateSample( Index, _isHigh ? Envelope.Volume : (byte)0, offset );
}
