using System.Threading;

namespace Emulotl;

public abstract class SystemPrompt
{
	private int _isClosed;

	public bool IsClosed => Interlocked.CompareExchange( ref _isClosed, 0, 0 ) != 0;

	public virtual bool IsCovering => true;

	protected void Close() => Interlocked.Exchange( ref _isClosed, 1 );
}
