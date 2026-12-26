namespace Emulotl.Gb;

public sealed class LengthCounter( int maximum )
{
	private const int Trigger = 0x80;
	private const int EnableBit = 0x40;

	private bool _isEnabled;

	public int Value;

	public void Clear()
	{
		Value = 0;
		_isEnabled = false;
	}

	public void Load( byte value ) => Value = maximum - (value & maximum - 1);

	public bool Tick() => _isEnabled && Value != 0 && --Value == 0;

	public void Restart()
	{
		if ( Value != 0 )
			return;

		Value = maximum;
		_isEnabled = false;
	}

	public bool WriteControl( byte value, bool isTickDue )
	{
		bool isEnabled = (value & EnableBit) != 0;
		bool hasExpired = false;
		if ( isEnabled && !_isEnabled && isTickDue && Value != 0 && --Value == 0 )
		{
			if ( (value & Trigger) != 0 )
				Value = maximum - 1;
			else
				hasExpired = true;
		}

		_isEnabled = isEnabled;
		return hasExpired;
	}

	public void DoSavestate( Savestate file )
	{
		file.Var( ref Value );
		file.Var( ref _isEnabled );
	}
}
