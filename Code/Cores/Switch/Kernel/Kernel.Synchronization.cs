namespace Emulotl.Switch;

public sealed partial class Kernel
{
	private const uint HasWaiters = 0x40000000;

	private readonly List<GuestThread> _conditionWaiters = new();
	private readonly List<GuestThread> _arbiterWaiters = new();
	private readonly List<GuestThread> _woken = new();

	public void Notify( Waitable waitable )
	{
		for ( int i = 0; i < waitable.Waiters.Count && waitable.IsSignaled; )
		{
			GuestThread thread = waitable.Waiters[i];
			if ( !thread.IsRestarting )
				thread.Cpu.X[1] = (ulong)thread.WaitObjects.IndexOf( waitable );
			Resume( thread, KernelResult.Success );
		}
	}

	public void WaitAndRestart( GuestThread thread, Waitable waitable )
	{
		Suspend( thread, -1 );
		thread.Cpu.PC -= 4;
		thread.IsRestarting = true;
		thread.WaitObjects.Add( waitable );
		waitable.Waiters.Add( thread );
	}

	public void TimeOut( GuestThread thread )
	{
		if ( thread.ConditionAddress != 0 )
			_conditionWaiters.Remove( thread );
		if ( thread.ArbiterAddress != 0 )
			_arbiterWaiters.Remove( thread );

		bool isSleeping = thread.WaitObjects.Count == 0 && thread.ConditionAddress == 0 && thread.ArbiterAddress == 0 && thread.MutexOwner == null;
		thread.ConditionAddress = 0;
		thread.ArbiterAddress = 0;
		RemoveMutexWaiter( thread );
		Resume( thread, isSleeping ? KernelResult.Success : KernelResult.TimedOut );
	}

	private uint WaitSynchronization( GuestThread thread, ulong handles, int count, long timeout )
	{
		if ( count is < 0 or > 64 )
			return KernelResult.OutOfRange;

		thread.WaitObjects.Clear();
		for ( int i = 0; i < count; i++ )
		{
			uint handle = Memory.Read32( handles + (ulong)i * 4 );
			Waitable waitable = GetObject<Waitable>( thread, handle );
			if ( waitable == null )
			{
				thread.WaitObjects.Clear();
				return KernelResult.InvalidHandle;
			}

			thread.WaitObjects.Add( waitable );
		}

		for ( int i = 0; i < count; i++ )
		{
			if ( !thread.WaitObjects[i].IsSignaled )
				continue;

			thread.WaitObjects.Clear();
			thread.Cpu.X[1] = (ulong)i;
			return KernelResult.Success;
		}

		if ( thread.IsCancelRequested )
		{
			thread.IsCancelRequested = false;
			thread.WaitObjects.Clear();
			return KernelResult.Cancelled;
		}

		if ( timeout == 0 )
		{
			thread.WaitObjects.Clear();
			return KernelResult.TimedOut;
		}

		foreach ( Waitable waitable in thread.WaitObjects )
			waitable.Waiters.Add( thread );
		thread.IsCancellable = true;
		Suspend( thread, timeout );
		return KernelResult.TimedOut;
	}

	private uint CancelSynchronization( uint handle )
	{
		GuestThread thread = Handles.Get<GuestThread>( handle );
		if ( thread == null )
			return KernelResult.InvalidHandle;

		if ( thread.State == ThreadState.Waiting && thread.IsCancellable )
			Resume( thread, KernelResult.Cancelled );
		else
			thread.IsCancelRequested = true;
		return KernelResult.Success;
	}

	private uint LockMutex( GuestThread thread, uint ownerHandle, ulong address, uint ownHandle )
	{
		if ( !Memory.IsMapped( address ) )
			return KernelResult.InvalidMemoryState;
		if ( Memory.Read32( address ) != (ownerHandle | HasWaiters) )
			return KernelResult.Success;

		GuestThread owner = Handles.Get<GuestThread>( ownerHandle );
		if ( owner == null )
			return KernelResult.InvalidHandle;

		thread.MutexAddress = address;
		thread.OwnHandle = ownHandle;
		Suspend( thread, -1 );
		AddMutexWaiter( owner, thread );
		return KernelResult.Success;
	}

	private uint UnlockMutex( GuestThread thread, ulong address )
	{
		if ( !Memory.IsMapped( address ) )
			return KernelResult.InvalidMemoryState;

		GuestThread next = ReleaseMutex( thread, address, out bool hasMore );
		Memory.Release32( address, next == null ? 0 : next.OwnHandle | (hasMore ? HasWaiters : 0) );
		if ( next != null )
			Resume( next, KernelResult.Success );
		return KernelResult.Success;
	}

	private uint WaitCondition( GuestThread thread, ulong mutexAddress, ulong conditionAddress, uint ownHandle, long timeout )
	{
		if ( !Memory.IsMapped( mutexAddress ) )
			return KernelResult.InvalidMemoryState;

		Memory.Release32( conditionAddress, 1 );
		UnlockMutex( thread, mutexAddress );
		if ( timeout == 0 )
			return KernelResult.TimedOut;

		thread.MutexAddress = mutexAddress;
		thread.ConditionAddress = conditionAddress;
		thread.OwnHandle = ownHandle;
		Suspend( thread, timeout );
		InsertByPriority( _conditionWaiters, thread );
		return KernelResult.TimedOut;
	}

	private void SignalCondition( ulong address, int count )
	{
		bool hasMore = false;
		_woken.Clear();
		foreach ( GuestThread thread in _conditionWaiters )
		{
			if ( thread.ConditionAddress != address )
				continue;

			if ( count > 0 && _woken.Count >= count )
			{
				hasMore = true;
				break;
			}

			_woken.Add( thread );
		}

		foreach ( GuestThread thread in _woken )
		{
			_conditionWaiters.Remove( thread );
			thread.ConditionAddress = 0;
			AcquireMutex( thread );
		}

		if ( !hasMore && Memory.IsMapped( address ) )
			Memory.Release32( address, 0 );
	}

	private void AcquireMutex( GuestThread thread )
	{
		if ( !Memory.IsMapped( thread.MutexAddress ) )
		{
			Resume( thread, KernelResult.InvalidMemoryState );
			return;
		}

		uint value;
		do
			value = Memory.Read32( thread.MutexAddress );
		while ( !Memory.TryExchange32( thread.MutexAddress, value, value == 0 ? thread.OwnHandle : value | HasWaiters ) );

		if ( value == 0 )
		{
			Resume( thread, KernelResult.Success );
			return;
		}

		if ( Handles.Get<GuestThread>( value & ~HasWaiters ) is { } owner )
		{
			AddMutexWaiter( owner, thread );
		}
		else
		{
			Resume( thread, KernelResult.InvalidHandle );
		}
	}

	private void AddMutexWaiter( GuestThread owner, GuestThread thread )
	{
		thread.MutexOwner = owner;
		InsertByPriority( owner.MutexWaiters, thread );
		UpdatePriority( owner );
	}

	private void RemoveMutexWaiter( GuestThread thread )
	{
		GuestThread owner = thread.MutexOwner;
		if ( owner == null )
			return;

		thread.MutexOwner = null;
		owner.MutexWaiters.Remove( thread );
		UpdatePriority( owner );
	}

	private GuestThread ReleaseMutex( GuestThread owner, ulong address, out bool hasMore )
	{
		GuestThread next = null;
		hasMore = false;
		for ( int i = 0; i < owner.MutexWaiters.Count; )
		{
			GuestThread waiter = owner.MutexWaiters[i];
			if ( waiter.MutexAddress != address )
			{
				i++;
				continue;
			}

			owner.MutexWaiters.RemoveAt( i );
			if ( next == null )
			{
				next = waiter;
				next.MutexOwner = null;
				continue;
			}

			hasMore = true;
			waiter.MutexOwner = next;
			InsertByPriority( next.MutexWaiters, waiter );
		}

		if ( next == null )
			return null;

		UpdatePriority( owner );
		UpdatePriority( next );
		return next;
	}

	private void UpdatePriority( GuestThread thread )
	{
		while ( thread != null )
		{
			int priority = thread.MutexWaiters.Count > 0 ? Math.Min( thread.BasePriority, thread.MutexWaiters[0].Priority ) : thread.BasePriority;
			if ( priority == thread.Priority )
				return;

			Dequeue( thread );
			thread.Priority = priority;
			Enqueue( thread );
			Reinsert( _conditionWaiters, thread );
			Reinsert( _arbiterWaiters, thread );
			if ( thread.MutexOwner != null )
				Reinsert( thread.MutexOwner.MutexWaiters, thread );
			thread = thread.MutexOwner;
		}
	}

	private static void Reinsert( List<GuestThread> list, GuestThread thread )
	{
		if ( list.Remove( thread ) )
			InsertByPriority( list, thread );
	}

	private static void InsertByPriority( List<GuestThread> list, GuestThread thread )
	{
		int index = list.Count;
		while ( index > 0 && list[index - 1].Priority > thread.Priority )
			index--;
		list.Insert( index, thread );
	}

	private uint WaitForAddress( GuestThread thread, ulong address, uint type, int value, long timeout )
	{
		if ( type > 2 )
			return KernelResult.InvalidEnum;
		if ( !Memory.IsMapped( address ) )
			return KernelResult.InvalidMemoryState;

		int current;
		do
		{
			current = (int)Memory.Read32( address );
			if ( type == 2 ? current != value : current >= value )
				return KernelResult.InvalidState;
		}
		while ( type == 1 && !Memory.TryExchange32( address, (uint)current, (uint)(current - 1) ) );

		if ( timeout == 0 )
			return KernelResult.TimedOut;

		thread.ArbiterAddress = address;
		Suspend( thread, timeout );
		InsertByPriority( _arbiterWaiters, thread );
		return KernelResult.TimedOut;
	}

	private uint SignalToAddress( ulong address, uint type, int value, int count )
	{
		if ( type > 2 )
			return KernelResult.InvalidEnum;
		if ( !Memory.IsMapped( address ) )
			return KernelResult.InvalidMemoryState;

		if ( type != 0 )
		{
			int waiting = _arbiterWaiters.Count( thread => thread.ArbiterAddress == address );
			int change = 1;
			if ( type == 2 && waiting > 0 )
				change = count <= 0 ? -2 : waiting < count ? -1 : 0;
			if ( !Memory.TryExchange32( address, (uint)value, (uint)(value + change) ) )
				return KernelResult.InvalidState;
		}

		int woken = 0;
		for ( int i = 0; i < _arbiterWaiters.Count && (count <= 0 || woken < count); )
		{
			GuestThread thread = _arbiterWaiters[i];
			if ( thread.ArbiterAddress != address )
			{
				i++;
				continue;
			}

			_arbiterWaiters.RemoveAt( i );
			thread.ArbiterAddress = 0;
			Resume( thread, KernelResult.Success );
			woken++;
		}

		return KernelResult.Success;
	}
}
