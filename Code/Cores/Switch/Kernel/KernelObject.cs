namespace Emulotl.Switch;

public abstract class KernelObject
{
	private int _handles;

	public void AddHandle() => _handles++;

	public void RemoveHandle()
	{
		if ( --_handles == 0 )
			OnClosed();
	}

	protected virtual void OnClosed() { }
}

public abstract class Waitable : KernelObject
{
	public readonly List<GuestThread> Waiters = new();

	public abstract bool IsSignaled { get; }
}

public sealed class KernelEvent : Waitable
{
	private readonly Kernel _kernel;
	private bool _signaled;

	public override bool IsSignaled => _signaled;
	public WritableEvent Writable { get; }

	public KernelEvent( Kernel kernel )
	{
		_kernel = kernel;
		Writable = new WritableEvent( this );
	}

	public void Signal()
	{
		if ( _signaled )
			return;

		_signaled = true;
		_kernel.Notify( this );
	}

	public void Clear() => _signaled = false;
}

public sealed class WritableEvent( KernelEvent readable ) : KernelObject
{
	public KernelEvent Readable { get; } = readable;
}

public sealed class ProcessObject : Waitable
{
	public override bool IsSignaled => false;
}

public sealed class SharedMemory : KernelObject
{
	public readonly List<PageRun> Runs = new();
	public readonly int Offset;

	public SharedMemory( AddressSpace space, int size )
	{
		if ( !space.SystemPages.TryAllocate( size >> GuestMemory.PageBits, Runs ) || Runs.Count != 1 )
			throw new InvalidOperationException( "No contiguous memory left for shared memory" );

		Offset = Runs[0].Start << GuestMemory.PageBits;
	}
}

public sealed class TransferMemory( AddressSpace space, ulong address, ulong size ) : KernelObject
{
	public readonly List<PageRun> Runs = new();

	public ulong Address => address;
	public ulong Size => size;

	protected override void OnClosed() => space.EndBorrow( address, size );
}

public sealed class CodeMemory( AddressSpace space, ulong address, ulong size ) : KernelObject
{
	public readonly List<PageRun> Runs = new();

	public ulong Size => size;

	protected override void OnClosed() => space.EndBorrow( address, size );
}
