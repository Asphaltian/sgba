using System.Threading;

namespace Emulotl.Switch;

public sealed class GpuJob( Action work )
{
	private int _isDone = 1;

	public bool IsDone => Interlocked.CompareExchange( ref _isDone, 0, 0 ) != 0;

	public void Begin() => Interlocked.Exchange( ref _isDone, 0 );

	public void Run() => work();

	public void Finish() => Interlocked.Exchange( ref _isDone, 1 );
}
