namespace Emulotl.Gb;

public sealed class GbSerial( Gb gb )
{
	private const int SlowClockBit = 0x80;
	private const int FastClockBit = 4;
	private const byte Active = 0x80;
	private const byte InternalClock = 1;

	private int _clockBit = SlowClockBit;
	private bool _clock;
	private int _bits;
	private bool _sentBit;

	public GbSerial Partner { get; set; }
	public int ClockBit => _clockBit;

	private bool IsNextBitHigh => (gb.Io[Register.SB] & 0x80) != 0;

	public void Reset()
	{
		_clockBit = SlowClockBit;
		_clock = _sentBit = false;
		_bits = 0;
		gb.Io[Register.SC] = 0x7E;
	}

	public void WriteControl( byte value )
	{
		_bits = 0;
		if ( !gb.IsColorMode )
			value |= 2;
		if ( _clock )
			ToggleClock();

		gb.Io[Register.SC] = (byte)(value | 0x7C);
		_clockBit = gb.IsColorMode && (value & 2) != 0 ? FastClockBit : SlowClockBit;
		if ( (value & (Active | InternalClock)) == (Active | InternalClock) )
			StartBit();
	}

	public void ToggleClock()
	{
		_clock = !_clock;
		if ( _clock || (gb.Io[Register.SC] & (Active | InternalClock)) != (Active | InternalClock) )
			return;

		ShiftIn( Partner?.ExchangeBit( _sentBit ) ?? true );
		if ( _bits != 0 )
			StartBit();
	}

	public void DoSavestate( Savestate file )
	{
		file.Section( "SERI" );
		file.Var( ref _clockBit );
		file.Var( ref _clock );
		file.Var( ref _bits );
		file.Var( ref _sentBit );
	}

	private void StartBit() => _sentBit = IsNextBitHigh;

	private bool ExchangeBit( bool bit )
	{
		byte control = gb.Io[Register.SC];
		if ( (control & Active) == 0 )
			return false;
		if ( (control & InternalClock) != 0 )
			return true;

		bool sent = IsNextBitHigh;
		ShiftIn( bit );
		return sent;
	}

	private void ShiftIn( bool bit )
	{
		gb.Io[Register.SB] = (byte)(gb.Io[Register.SB] << 1 | (bit ? 1 : 0));
		if ( ++_bits < 8 )
			return;

		_bits = 0;
		gb.Io[Register.SC] &= unchecked((byte)~Active);
		gb.Io[Register.IF] |= Interrupt.Serial;
	}
}
