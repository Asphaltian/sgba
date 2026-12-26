using System.Diagnostics;

namespace Emulotl.Switch;

public sealed partial class Kernel
{
	public const long CyclesPerSecond = 1_020_000_000;
	public const long CyclesPerFrame = CyclesPerSecond / 60;
	public const int CoreCount = 4;
	public const int ReaderThread = CoreCount + 1;
	public const int HostThreads = ReaderThread + 1;

	private const long SliceCycles = 25_000;
	private const long RotationCycles = CyclesPerSecond / 100;
	private const int PriorityCount = 64;
	private const int ThreadLimit = 608;
	private const int ThreadLocalSize = 0x200;

	private readonly List<GuestThread>[,] _ready = new List<GuestThread>[CoreCount, PriorityCount];
	private readonly ulong[] _readyMask = new ulong[CoreCount];
	private readonly long[] _clocks = new long[CoreCount];
	private readonly PriorityQueue<(KernelTimer Timer, int Version), long> _timers = new();
	private readonly Queue<ulong> _freeThreadLocals = new();
	private readonly KernelTimer _rotation;
	private readonly CodeRunner _runner;
	private readonly ulong[] _entropy = new ulong[4];
	private long _now;
	private int _core = -1;
	private ulong _nextId = 0x51;
	private ulong _processLocal;

	public readonly GuestMemory Memory;
	public readonly AddressSpace Space;
	public readonly CodeCache Code;
	public readonly HandleTable Handles = new();
	public readonly ProcessObject Process = new();
	public readonly List<GuestThread> Threads = new();

	public Func<string, Service> ConnectPort { get; set; }
	public ulong ProcessId => 0x51;
	public ulong ProgramId { get; set; }
	public bool HasExited { get; private set; }

	public long Time => _core >= 0 ? _clocks[_core] : _now;
	public ulong Ticks => ToTicks( Time );

	public Kernel( GuestMemory memory )
	{
		Memory = memory;
		Space = new AddressSpace( memory );
		Code = new CodeCache( memory );
		_runner = Code.CreateRunner();
		Space.CodeChanged = ClearCode;
		_call = new IpcCall( this );
		for ( int core = 0; core < CoreCount; core++ )
		{
			for ( int priority = 0; priority < PriorityCount; priority++ )
				_ready[core, priority] = new List<GuestThread>();
			_lanes[core] = new CodeLane( this, core, Code.CreateRunner(), memory.SafePoints[core + 1] );
		}

		for ( int i = 0; i < _entropy.Length; i++ )
			_entropy[i] = (ulong)Random.Shared.NextInt64();

		_rotation = new KernelTimer( RotateThreads );
		Schedule( _rotation, RotationCycles );
	}

	public static ulong ToTicks( long cycles ) => (ulong)cycles * 8 / 425;

	public static long FromNanoseconds( long nanoseconds ) => nanoseconds / 1000 * 1020 + nanoseconds % 1000 * 1020 / 1000;

	public ulong Entropy( int index ) => _entropy[index];

	public void Exit() => HasExited = true;

	public void Schedule( KernelTimer timer, long delay )
	{
		timer.Cancel();
		_timers.Enqueue( (timer, timer.Version), Time + delay );
	}

	public void RunUntil( long end )
	{
		if ( Code.Recompiler.HasFinished )
		{
			ParkLanes();
			Code.Recompiler.InstallFinished();
		}

		Memory.SafePoints[0].LeaveSafeRegion();
		try
		{
			RunSlices( end );
		}
		finally
		{
			Memory.SafePoints[0].EnterSafeRegion();
		}
	}

	private void RunSlices( long end )
	{
		StartFollowing();
		while ( _now < end && !HasExited )
		{
			Memory.SafePoints[0].Pass();
			FireTimers();
			long next = _timers.TryPeek( out _, out long due ) ? Math.Min( due, end ) : end;
			long slice = Math.Min( _now + SliceCycles, next );
			StartLanes( slice );
			bool isBusy = false;
			for ( int core = 0; core < CoreCount; core++ )
				isBusy |= RunCore( core, slice );
			isBusy |= FollowLanes( slice );
			_now = Math.Max( _now, isBusy ? slice : next );
		}

		FireTimers();
		StopFollowing();
	}

	private void FireTimers()
	{
		while ( _timers.TryPeek( out (KernelTimer Timer, int Version) entry, out long due ) && due <= _now )
		{
			_timers.Dequeue();
			if ( entry.Timer.Version == entry.Version )
				entry.Timer.Fire();
		}
	}

	private bool RunCore( int core, long until )
	{
		_clocks[core] = Math.Max( _clocks[core], _now );
		_core = core;
		bool isBusy = false;
		while ( _clocks[core] < until && !HasExited && TakeThread( core ) is { } thread )
		{
			isBusy = true;
			if ( _lanes[core].Thread is not null || thread.Lane is not null )
			{
				CodeLane lane = thread.Lane ?? _lanes[core];
				if ( lane.Thread == thread && lane.Core == core )
				{
					if ( !lane.HasReached( until ) )
						break;
					Collect( lane );
				}
				else
				{
					Recall( lane );
				}

				continue;
			}

			_clocks[core] = Math.Max( _clocks[core], thread.ReadyTime );
			if ( _clocks[core] >= until )
				break;
			if ( IsParallel( thread, core ) )
			{
				StartLane( thread, core, until );
			}
			else
			{
				_isOwnBusy = true;
				Execute( thread, core, until );
			}
		}

		_core = -1;
		return isBusy;
	}

	private void Execute( GuestThread thread, int core, long until )
	{
		ArmThread cpu = thread.Cpu;
		long budget = Math.Max( (until - _clocks[core]) / _cyclesPerInstruction, 1 );
		cpu.Deadline = _clocks[core] + budget;
		cpu.Left = budget;
		cpu.PendingCall = -1;
		_runner.Run( cpu );
		long used = (budget - cpu.Left) * _cyclesPerInstruction;
		_clocks[core] += used;
		thread.RunningTime += used;
		Finish( thread );
	}

	private void Finish( GuestThread thread )
	{
		ArmThread cpu = thread.Cpu;
		if ( cpu.CodeWritten != ulong.MaxValue )
		{
			cpu.CodeWritten = ulong.MaxValue;
			ClearCode();
		}

		if ( cpu.PendingCall >= 0 )
			Call( thread, cpu.PendingCall );
	}

	private GuestThread TakeThread( int core )
	{
		if ( _readyMask[core] != 0 )
			return _ready[core, System.Numerics.BitOperations.TrailingZeroCount( _readyMask[core] )][0];

		GuestThread best = null;
		for ( int other = 0; other < CoreCount; other++ )
		{
			ulong mask = _readyMask[other];
			bool isFirst = true;
			while ( mask != 0 )
			{
				int priority = System.Numerics.BitOperations.TrailingZeroCount( mask );
				mask &= mask - 1;
				foreach ( GuestThread thread in _ready[other, priority] )
				{
					if ( !isFirst && thread.Lane is null && (thread.AffinityMask >> core & 1) != 0 && (best == null || priority < best.Priority) )
						best = thread;
					isFirst = false;
				}
			}
		}

		if ( best != null )
			Move( best, core );
		return best;
	}

	private void Move( GuestThread thread, int core )
	{
		Dequeue( thread );
		thread.Core = core;
		Enqueue( thread );
	}

	private void Enqueue( GuestThread thread )
	{
		if ( !thread.CanRun )
			return;

		_ready[thread.Core, thread.Priority].Add( thread );
		_readyMask[thread.Core] |= 1UL << thread.Priority;
	}

	private void Dequeue( GuestThread thread )
	{
		List<GuestThread> queue = _ready[thread.Core, thread.Priority];
		if ( queue.Remove( thread ) && queue.Count == 0 )
			_readyMask[thread.Core] &= ~(1UL << thread.Priority);
	}

	private void Rotate( int core, int priority )
	{
		List<GuestThread> queue = _ready[core, priority];
		if ( queue.Count < 2 )
			return;

		GuestThread first = queue[0];
		queue.RemoveAt( 0 );
		queue.Add( first );
	}

	private void RotateThreads()
	{
		for ( int core = 0; core < CoreCount; core++ )
			Rotate( core, core == CoreCount - 1 ? 63 : 59 );
		Schedule( _rotation, RotationCycles );
	}

	private void Suspend( GuestThread thread, long timeout )
	{
		Dequeue( thread );
		thread.State = ThreadState.Waiting;
		if ( timeout >= 0 )
			Schedule( thread.Timeout, FromNanoseconds( timeout ) );
	}

	private void Resume( GuestThread thread, uint result )
	{
		if ( thread.State != ThreadState.Waiting )
			return;

		thread.Timeout.Cancel();
		foreach ( Waitable waitable in thread.WaitObjects )
			waitable.Waiters.Remove( thread );
		thread.WaitObjects.Clear();
		if ( thread.IsRestarting )
			thread.IsRestarting = false;
		else
			thread.Cpu.X[0] = result;

		thread.IsCancellable = false;
		thread.ReadyTime = Time;
		thread.State = ThreadState.Ready;
		Enqueue( thread );
	}

	public GuestThread CreateThread( ulong entry, ulong argument, ulong stack, int priority, int core )
	{
		if ( _processLocal == 0 )
			_processLocal = TakeThreadLocal();

		GuestThread thread = new( this, Memory )
		{
			Id = _nextId++,
			BasePriority = priority,
			Priority = priority,
			Core = core,
			IdealCore = core,
			AffinityMask = 1UL << core,
		};

		thread.Cpu.PC = entry;
		thread.Cpu.X[0] = argument;
		thread.Cpu.X[ArmThread.SP] = stack;
		thread.Cpu.TlsAddress = TakeThreadLocal();
		if ( Threads.Count == 0 )
			_mainPriority = priority;
		Threads.Add( thread );
		return thread;
	}

	public void StartThread( GuestThread thread )
	{
		thread.State = ThreadState.Ready;
		thread.ReadyTime = Time;
		Enqueue( thread );
	}

	private void ExitThread( GuestThread thread )
	{
		Dequeue( thread );
		while ( thread.MutexWaiters.Count > 0 )
			Resume( ReleaseMutex( thread, thread.MutexWaiters[0].MutexAddress, out _ ), KernelResult.InvalidState );

		thread.State = ThreadState.Exited;
		Memory.Fill( thread.Cpu.TlsAddress, ThreadLocalSize, 0 );
		_freeThreadLocals.Enqueue( thread.Cpu.TlsAddress );
		Threads.Remove( thread );
		Notify( thread );
		if ( Threads.Count == 0 )
			HasExited = true;
	}

	private ulong TakeThreadLocal()
	{
		if ( _freeThreadLocals.Count == 0 )
		{
			ulong page = Space.FindUnmapped( AddressSpace.Start, AddressSpace.CodeEnd, GuestMemory.PageSize );
			if ( Space.Allocate( page, GuestMemory.PageSize, MemoryKind.ThreadLocal, MemoryPermission.ReadWrite ) != KernelResult.Success )
				throw new GuestFault( "No memory left for a thread", page );

			for ( ulong offset = 0; offset < GuestMemory.PageSize; offset += ThreadLocalSize )
				_freeThreadLocals.Enqueue( page + offset );
		}

		return _freeThreadLocals.Dequeue();
	}
}
