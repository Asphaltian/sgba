namespace Emulotl.Gb;

public sealed class GbTimer( Gb gb )
{
	private const int StartDelay = 3;
	private const int TickLength = 4;
	private const int HeldDivider = -4;

	private enum Reload
	{
		None,
		Pending,
		Done
	}

	private ushort _divider;
	private int _cycles;
	private bool _isRunning;
	private Reload _reload;

	public ushort Divider => _divider;
	public bool IsReloading => _reload == Reload.Pending;
	public bool IsResettingDivider { get; private set; }

	public void Reset()
	{
		_divider = 0;
		_cycles = 0;
		_isRunning = false;
		_reload = Reload.None;
		SetDivider( 8 );
	}

	public void HoldDivider() => _cycles = HeldDivider;

	public void Run( int cycles )
	{
		if ( gb.Cpu.IsStopped )
		{
			gb.Audio.TickStopped();
			return;
		}

		_cycles += cycles;
		while ( _cycles > 0 )
		{
			if ( !_isRunning )
			{
				_isRunning = true;
				_cycles -= StartDelay;
				continue;
			}

			gb.Audio.TickEnvelopes();
			AdvanceReload();
			SetDivider( (ushort)(_divider + TickLength) );
			gb.Audio.Tick();
			_cycles -= TickLength;
		}
	}

	public void Write( int register, byte value )
	{
		switch ( register )
		{
			case Register.TIMA:
				if ( _reload != Reload.Done )
					gb.Io[register] = value;
				break;
			case Register.TMA:
				gb.Io[register] = value;
				if ( _reload != Reload.None )
					gb.Io[Register.TIMA] = value;
				break;
			case Register.TAC:
				WriteControl( value );
				break;
			default:
				ResetDivider();
				break;
		}
	}

	public void DoSavestate( Savestate file )
	{
		int reload = (int)_reload;
		file.Section( "TIMR" );
		file.Var( ref _divider );
		file.Var( ref _cycles );
		file.Var( ref _isRunning );
		file.Var( ref reload );
		_reload = (Reload)reload;
	}

	private void ResetDivider()
	{
		IsResettingDivider = true;
		SetDivider( 0 );
		IsResettingDivider = false;
		_isRunning = false;
		_cycles = 0;
	}

	private void SetDivider( ushort value )
	{
		int falling = _divider & ~value;
		byte control = gb.Io[Register.TAC];
		if ( (control & 4) != 0 && (falling & TriggerBit( control )) != 0 )
			Increment();
		if ( (falling & gb.Serial.ClockBit) != 0 )
			gb.Serial.ToggleClock();

		int audioBit = gb.IsDoubleSpeed ? 0x2000 : 0x1000;
		if ( (falling & audioBit) != 0 )
			gb.Audio.AdvanceSequencer();
		else if ( (~_divider & value & audioBit) != 0 )
			gb.Audio.PrepareEnvelopes();
		_divider = value;
	}

	private void AdvanceReload()
	{
		if ( _reload == Reload.Pending )
		{
			gb.Io[Register.IF] |= Interrupt.Timer;
			_reload = Reload.Done;
		}
		else
		{
			_reload = Reload.None;
		}
	}

	private void Increment()
	{
		if ( ++gb.Io[Register.TIMA] != 0 )
			return;

		gb.Io[Register.TIMA] = gb.Io[Register.TMA];
		_reload = Reload.Pending;
	}

	private void WriteControl( byte value )
	{
		byte old = gb.Io[Register.TAC];
		bool wasHigh = (old & 4) != 0 && (_divider & TriggerBit( old )) != 0;
		if ( wasHigh && ((value & 4) == 0 || (_divider & TriggerBit( value )) == 0) )
			Increment();
		gb.Io[Register.TAC] = value;
	}

	private static int TriggerBit( byte control ) => (control & 3) switch
	{
		0 => 512,
		1 => 8,
		2 => 32,
		_ => 128
	};
}
