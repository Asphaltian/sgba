using System.Collections.Concurrent;
using System.Threading;

namespace Emulotl;

public sealed class MainThreadQueue
{
	private readonly ConcurrentQueue<Action> _actions = new();

	public Action Queued { get; set; }
	public bool IsHeld { get; private set; }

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

	public void Post( Action action )
	{
		_actions.Enqueue( action );
		Queued?.Invoke();
	}

	public void WaitFor( SemaphoreSlim gate )
	{
		IsHeld = true;
		while ( !gate.Wait( 1 ) )
			RunPending();
		IsHeld = false;
	}

	public void RunPending()
	{
		for ( int count = _actions.Count; count > 0 && _actions.TryDequeue( out Action action ); count-- )
			action();
	}
}
