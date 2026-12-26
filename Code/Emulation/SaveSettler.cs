namespace Emulotl;

public sealed class SaveSettler
{
	private const int QuietChecks = 15;

	private bool _hasNewWrites;
	private bool _isPending;
	private int _quietChecks;

	public void Mark() => _hasNewWrites = true;

	public bool Consume()
	{
		if ( _hasNewWrites )
		{
			_hasNewWrites = false;
			_isPending = true;
			_quietChecks = 0;
			return false;
		}

		if ( !_isPending || ++_quietChecks <= QuietChecks )
			return false;

		_isPending = false;
		return true;
	}
}
