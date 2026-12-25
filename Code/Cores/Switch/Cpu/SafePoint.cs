using System.Threading;

namespace Emulotl.Switch;

public sealed class SafePoint
{
	private int _passed;
	private int _watchedAt;
	private int _safeRegions = 1;

	public bool IsSettled => Interlocked.CompareExchange( ref _safeRegions, 0, 0 ) != 0 || Interlocked.CompareExchange( ref _passed, 0, 0 ) != _watchedAt;

	public void Watch() => _watchedAt = Interlocked.CompareExchange( ref _passed, 0, 0 );

	public void Pass() => Interlocked.Increment( ref _passed );

	public void EnterSafeRegion()
	{
		Interlocked.Increment( ref _passed );
		Interlocked.Increment( ref _safeRegions );
	}

	public void LeaveSafeRegion()
	{
		Interlocked.Decrement( ref _safeRegions );
		Interlocked.Increment( ref _passed );
	}
}
