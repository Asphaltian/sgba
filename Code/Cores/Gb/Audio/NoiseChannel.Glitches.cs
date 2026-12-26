namespace Emulotl.Gb;

public sealed partial class NoiseChannel
{
	private static readonly byte[] LowGlitches =
	[
		0, 0, 4, 2, 2, 2, 0, 0,
		0, 0, 2, 4, 2, 2, 0, 0,
		1, 2, 0, 1, 5, 3, 0, 0,
		0, 0, 0, 0, 2, 2, 0, 0,
		0, 2, 2, 2, 0, 0, 0, 0,
		6, 0, 2, 2, 0, 0, 0, 0,
		0, 0, 0, 0, 0, 0, 0, 0,
		0, 0, 0, 0, 0, 0, 0, 0
	];

	private void StepOnReload( byte value )
	{
		int previous = _counter - 1 & CounterMask;
		bool rises = !IsBitHigh( _counter, Clock ) && IsBitHigh( _counter, value ) && IsBitHigh( _counter, 0x70 );
		if ( rises && IsBitHigh( previous, Clock ) && !IsBitHigh( previous, value ) && IsBitHigh( previous, 0x70 ) )
			StepShifter();
	}

	private void ChangeClock( byte value )
	{
		byte old = Clock;
		bool wasNarrow = _isNarrow;
		_isNarrow = (value & 8) != 0;
		gb.Io[Register.NR43] = value;
		if ( (old & 0xF0) == (value & 0xF0) )
			return;

		int counter = _counter;
		if ( !gb.IsColor && _hasJustReloaded )
			counter |= counter - 1 & CounterMask;

		bool wasHigh = IsBitHigh( counter, old );
		bool isBetweenHigh = IsBitHigh( counter, (byte)(old & 0x7F | value & 0x80) );
		bool isHigh = IsBitHigh( counter, value );
		if ( !gb.IsColor && wasHigh && !isBetweenHigh )
			_feedback = Feedback;

		if ( gb.IsColor )
			Disturb( old, value, wasHigh, isBetweenHigh, isHigh, wasNarrow );
		else
			DisturbColorless( value, counter, wasHigh, isBetweenHigh, isHigh );

		if ( !gb.IsColor && isBetweenHigh && !isHigh )
			_feedback = Feedback;
	}

	private static bool IsBitHigh( int counter, byte clock ) => (counter >> (clock >> 4) & 1) != 0;

	private void Disturb( byte old, byte value, bool wasHigh, bool isBetweenHigh, bool isHigh, bool wasNarrow )
	{
		if ( !wasHigh && isHigh )
			StepShifter();
		else if ( wasHigh != isHigh || isHigh == isBetweenHigh )
			return;
		else if ( !isHigh )
			CorruptLow( (value & 0x80) != 0 ? LowGlitches[(old & 0x70) >> 1 | (value & 0x70) >> 4] : 0 );
		else if ( (value & 0x80) == 0 )
			StepShifter();
		else
			CorruptHigh( old >> 4 & 7, value >> 4 & 7, wasNarrow );
	}

	private void DisturbColorless( byte value, int counter, bool wasHigh, bool isBetweenHigh, bool isHigh )
	{
		bool isFast = (value & 0xF0) <= 0x20;
		if ( wasHigh == isHigh )
		{
			if ( !isHigh && isBetweenHigh )
				ClockShifter( 0 );
			else if ( !isHigh && isFast && (counter & 8) != 0 )
				StepShifter();
			return;
		}

		if ( wasHigh )
			return;

		bool isNarrow = _isNarrow;
		_isNarrow = true;
		ClockShifter( 0 );
		_isNarrow = isNarrow;
		if ( !isFast || !isBetweenHigh || (counter & 8) != 0 )
			return;

		StepShifter();
		_shifter = (ushort)(_shifter & ~HighBits | (_shifter & HighBits >> 1) << 1);
	}

	private void CorruptHigh( int old, int value, bool wasNarrow )
	{
		if ( (old ^ 7) + value <= 7 && ((old ^ 7) & value) == 0 )
			return;

		_shifter = (ushort)(_shifter & ~0x80 | _shifter >> 1 & 0x80);
		if ( value == 3 && old is 0 or 2 or 4 )
		{
			int kept = 0x545;
			if ( old == 2 )
				kept = 0x555 | ((_shifter & 0xC) == 0xC ? 8 : 0) | ((_shifter & 0xC00) == 0xC00 ? 0x800 : 0);
			_shifter &= (ushort)(_shifter >> 1 | kept);
			Emit( 0 );
		}

		if ( !_isNarrow && wasNarrow && _hasShiftedNarrow )
			_shifter = (ushort)(_shifter & ~0x40 | (_wasBit7High ? 0x40 : 0));
		_shifter |= (ushort)HighBits;
		_hasShiftedNarrow = _isNarrow;
	}

	private void CorruptLow( int glitch )
	{
		ushort previous = _shifter;
		switch ( glitch )
		{
			case 1:
				StepShifter();
				ClearSecondBit();
				break;
			case 2:
				StepShifter();
				_shifter &= (ushort)(previous | 1);
				break;
			case 3:
				CopySecondBit();
				break;
			case 4:
				StepShifter();
				_shifter &= (ushort)(previous | (_isNarrow ? ~0x2022 : ~0x2002));
				break;
			case 5:
				if ( (_shifter & 3) == 2 )
					_shifter &= (ushort)~HighBits;
				if ( (_shifter & 0x19) == 8 )
					_shifter &= unchecked((ushort)~8);
				CopySecondBit();
				break;
			case 6:
				StepShifter();
				ClearBelowHighBits();
				ClearSecondBit();
				break;
			default:
				StepShifter();
				break;
		}
	}

	private void ClearSecondBit()
	{
		if ( (_shifter & 3) == 2 )
			_shifter &= unchecked((ushort)~2);
	}

	private void CopySecondBit()
	{
		_shifter = (ushort)(_shifter & ~1 | _shifter >> 1 & 1);
		Emit( 0 );
		_hasShiftedNarrow = _isNarrow;
	}

	private void ClearBelowHighBits()
	{
		if ( _isNarrow && (_shifter & 0x71) == 0x20 || (_shifter & 0x71) == 0x61 )
			_shifter &= unchecked((ushort)~0x20);
		if ( (_shifter & 0x7001) is 0x2000 or 0x6001 )
			_shifter &= unchecked((ushort)~0x2000);
	}
}
