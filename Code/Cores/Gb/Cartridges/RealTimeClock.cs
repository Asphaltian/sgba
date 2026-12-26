namespace Emulotl.Gb;

public abstract class RealTimeClock
{
	private const int SyncInterval = Gb.ClockRate / 16;

	private int _cycles;

	protected long LastSecond = Now;

	protected static long Now => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

	public void Run( int cycles )
	{
		_cycles += cycles;
		if ( _cycles < SyncInterval )
			return;

		_cycles -= SyncInterval;
		Advance( Now );
	}

	public void Load( ReadOnlySpan<byte> data )
	{
		if ( TryLoad( data ) && LastSecond <= Now )
		{
			Advance( Now );
			return;
		}

		LastSecond = Now;
		Invalidate();
	}

	public abstract byte[] Save();

	public virtual void DoSavestate( Savestate file )
	{
		file.Var( ref _cycles );
		file.Var( ref LastSecond );
	}

	protected void RestartSecond() => _cycles = 0;

	protected abstract void Advance( long now );

	protected abstract bool TryLoad( ReadOnlySpan<byte> data );

	protected abstract void Invalidate();
}
