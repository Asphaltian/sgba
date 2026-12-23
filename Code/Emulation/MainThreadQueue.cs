using System.Collections.Concurrent;
using System.Threading;

namespace Emulotl;

public sealed class MainThreadQueue
{
	private readonly ConcurrentQueue<Action> _actions = new();

	public Action Queued { get; set; }

	public void Run( Action action )
	{
		if ( ThreadSafe.IsMainThread )
		{
			action();
			return;
		}

		Exception error = null;
		SemaphoreSlim done = new( 0, 1 );

		_actions.Enqueue( () =>
		{
			try { action(); }
			catch ( Exception ex ) { error = ex; }
			finally { done.Release(); }
		} );

		Queued?.Invoke();
		done.Wait();

		if ( error != null )
			throw new InvalidOperationException( error.Message, error );
	}

	public void RunPending()
	{
		while ( _actions.TryDequeue( out Action action ) )
			action();
	}
}
