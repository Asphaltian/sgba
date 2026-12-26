namespace Emulotl.Gb;

public sealed class PulseChannel( Gb gb, GbAudio audio, int index )
{
	private const int SampleCount = 8;
	private const int HighPeriods = 0x400;

	private static readonly byte[] Duties = [0b10000000, 0b10000001, 0b11100001, 0b01111110];

	private readonly int _registers = index == 0 ? Register.NR10 : Register.NR21 - 1;
	private int _sample;
	private ushort _countdown;
	private int _delay;
	private bool _isSuppressed;
	private bool _hasTicked;
	private bool _hasJustReloaded;
	private bool _isClocked;
	private bool _isHigh;

	public VolumeEnvelope Envelope { get; } = new();
	public LengthCounter Length { get; } = new( 64 );
	public ushort Period;
	public bool IsActive;

	private byte Control => gb.Io[_registers + 2];
	private int Reload => (Period ^ 0x7FF) * 2;
	private bool IsSampleHigh => (Duties[gb.Io[_registers + 1] >> 6] >> _sample & 1) != 0;

	public void Clear()
	{
		_sample = 0;
		_countdown = 0;
		_delay = 0;
		_isSuppressed = _hasTicked = _hasJustReloaded = _isClocked = _isHigh = false;
		Period = 0;
		IsActive = false;
		Envelope.Clear();
		Length.Clear();
	}

	public void PowerOn() => _countdown = 0xFFFF;

	public void Run( int cycles )
	{
		if ( !IsActive && (gb.IsColor || !_isClocked) )
			return;

		_delay = _delay < cycles ? 0 : _delay - cycles;
		int left = cycles;
		while ( left > _countdown )
		{
			left -= _countdown + 1;
			_countdown = (ushort)(Reload + 1);
			MoveSample( 1 );
			_isHigh = IsSampleHigh;
			_isSuppressed = false;
			_hasTicked = true;
			if ( IsActive )
				UpdateSample( cycles - left );
		}

		_hasJustReloaded = left == 0;
		_countdown -= (ushort)left;
	}

	public void WriteEnvelope( byte value )
	{
		if ( (value & 0xF8) == 0 )
		{
			gb.Io[_registers + 2] = value;
			_isClocked = false;
			Stop();
		}
		else if ( IsActive )
		{
			Envelope.Rewrite( Control, value, gb.IsColor );
			UpdateSample( 0 );
		}
	}

	public void WritePeriodLow( byte value )
	{
		Period = (ushort)(Period & 0x700 | value);
		ReloadIfDue();
	}

	public void WritePeriodHigh( byte value )
	{
		if ( (value & 0x80) == 0 && IsActive && (gb.Io[_registers + 4] & 7) == 7 && (value & 7) != 7 )
			UndoStep();

		ushort oldPeriod = Period;
		Period = (ushort)(Period & 0xFF | (value & 7) << 8);
		ReloadIfDue();
		if ( (value & 0x80) != 0 )
			Trigger( (value & 4) != 0, oldPeriod );
	}

	public void TickEnvelope()
	{
		if ( Envelope.Tick( Control ) && IsActive )
			UpdateSample( 0 );
	}

	public void PrepareEnvelope()
	{
		if ( IsActive )
			Envelope.Prepare( Control );
	}

	public void Stop( int offset = 0 )
	{
		IsActive = false;
		audio.UpdateSample( index, 0, offset );
	}

	public void DoSavestate( Savestate file )
	{
		file.Var( ref _sample );
		file.Var( ref _countdown );
		file.Var( ref _delay );
		file.Var( ref _isSuppressed );
		file.Var( ref _hasTicked );
		file.Var( ref _hasJustReloaded );
		file.Var( ref _isClocked );
		file.Var( ref _isHigh );
		file.Var( ref Period );
		file.Var( ref IsActive );
		Envelope.DoSavestate( file );
		Length.DoSavestate( file );
	}

	private void MoveSample( int step ) => _sample = _sample + step & SampleCount - 1;

	private void ReloadIfDue()
	{
		if ( _hasJustReloaded )
			_countdown = (ushort)(Reload + 1);
	}

	private void UndoStep()
	{
		if ( !gb.IsColor && (_countdown & 1) == 0 || !_hasTicked || _countdown >> 1 != (Period ^ 0x7FF) )
			return;

		MoveSample( -1 );
		_isSuppressed = false;
	}

	private void Trigger( bool isPeriodHigh, ushort oldPeriod )
	{
		byte control = Control;
		_isClocked = (control & 0xF8) != 0;
		_hasTicked = false;
		Envelope.Unlock();

		bool hasStepped = gb.IsColor && !isPeriodHigh && StepsOnTrigger();
		if ( hasStepped )
			MoveSample( 1 );

		if ( IsActive )
		{
			bool isLate = gb.IsColor && !hasStepped && Period == 0x7FF && oldPeriod != 0x7FF && _isSuppressed;
			_isSuppressed &= !hasStepped;
			_delay = 4 - audio.HalfClock + (isLate ? 2 : 0);
		}
		else
		{
			_delay = 6 - audio.HalfClock;
		}

		_countdown = (ushort)(Reload + _delay);
		Envelope.Start( control );
		if ( IsActive )
		{
			UpdateSample( 0 );
		}
		else if ( _isClocked )
		{
			IsActive = true;
			audio.UpdateSample( index, 0, 0 );
			_isSuppressed = !hasStepped;
		}

		Length.Restart();
	}

	private bool StepsOnTrigger()
	{
		int countdown = IsActive ? _countdown - 1 : _countdown;
		return ((countdown - _delay) / 2 & HighPeriods) == 0 && !(IsActive && _hasJustReloaded);
	}

	private void UpdateSample( int offset )
	{
		if ( _isSuppressed )
			return;

		bool isHigh = gb.IsColor ? IsSampleHigh : _isHigh;
		audio.UpdateSample( index, isHigh ? Envelope.Volume : (byte)0, offset );
	}
}
