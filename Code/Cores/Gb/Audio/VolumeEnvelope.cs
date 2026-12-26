namespace Emulotl.Gb;

public sealed class VolumeEnvelope
{
	private const int Upwards = 8;
	private const int LengthMask = 7;

	private byte _countdown;
	private bool _isTicking;
	private bool _isLocked;
	private bool _locksNext;

	public byte Volume;

	public void Clear()
	{
		Volume = _countdown = 0;
		_isTicking = _isLocked = _locksNext = false;
	}

	public void Start( byte control )
	{
		Volume = (byte)(control >> 4);
		_countdown = (byte)(control & LengthMask);
	}

	public void Unlock() => _isLocked = _isTicking = false;

	public void CountDown()
	{
		if ( !_isTicking )
			_countdown = (byte)(_countdown - 1 & LengthMask);
	}

	public void Prepare( byte control )
	{
		if ( _countdown != 0 )
			return;

		_countdown = (byte)(control & LengthMask);
		if ( _countdown == 0 )
		{
			StopTicking();
		}
		else if ( !_isTicking )
		{
			_isTicking = true;
			_locksNext = Volume == ((control & Upwards) != 0 ? 0xF : 0);
		}
	}

	public bool Tick( byte control )
	{
		if ( !_isTicking )
			return false;

		StopTicking();
		if ( _isLocked || (control & LengthMask) == 0 )
			return false;

		Volume += (byte)((control & Upwards) != 0 ? 1 : -1);
		return true;
	}

	public void Rewrite( byte old, byte value, bool isColor )
	{
		if ( isColor )
		{
			Change( old, value );
			return;
		}

		Change( old, 0xFF );
		Change( 0xFF, value );
	}

	public void DoSavestate( Savestate file )
	{
		file.Var( ref Volume );
		file.Var( ref _countdown );
		file.Var( ref _isTicking );
		file.Var( ref _isLocked );
		file.Var( ref _locksNext );
	}

	private void StopTicking()
	{
		if ( _isTicking )
			_isLocked |= _locksNext;
		_isTicking = false;
	}

	private void Change( byte old, byte value )
	{
		if ( _isTicking )
			_countdown = (byte)(value & LengthMask);

		bool isUp = (value & Upwards) != 0;
		bool wasOff = (old & LengthMask) == 0;
		bool ticks = !_isLocked && ((value & LengthMask) != 0 && wasOff || (value & 0xF) == Upwards && (old & 0xF) == Upwards);
		if ( ((value ^ old) & Upwards) != 0 )
		{
			Volume = (byte)((isUp ? wasOff && !_isLocked ? ~Volume : 0xE - Volume : 0x10 - Volume) & 0xF);
			ticks &= !isUp;
		}

		if ( ticks )
			Volume = (byte)(Volume + (isUp ? 1 : -1) & 0xF);
		else if ( (value & LengthMask) == 0 )
			StopTicking();
	}
}
