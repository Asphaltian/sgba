namespace Emulotl.Switch;

public enum ThreadState
{
	Created,
	Ready,
	Waiting,
	Exited,
}

public sealed class GuestThread : Waitable
{
	public readonly ArmThread Cpu;
	public readonly KernelTimer Timeout;
	public readonly List<Waitable> WaitObjects = new();
	public readonly List<GuestThread> MutexWaiters = new();

	public ulong Id;
	public int BasePriority;
	public int Priority;
	public int Core;
	public int IdealCore;
	public ulong AffinityMask;
	public ThreadState State;
	public bool IsPaused;
	public bool IsRestarting;
	public bool IsCancelRequested;
	public bool IsCancellable;
	public long ReadyTime;
	public long RunningTime;

	public uint OwnHandle;
	public ulong MutexAddress;
	public ulong ConditionAddress;
	public ulong ArbiterAddress;
	public GuestThread MutexOwner;
	public CodeLane Lane;

	public override bool IsSignaled => State == ThreadState.Exited;
	public bool CanRun => State == ThreadState.Ready && !IsPaused;

	public GuestThread( Kernel kernel, GuestMemory memory )
	{
		Cpu = new ArmThread( memory );
		Timeout = new KernelTimer( () => kernel.TimeOut( this ) );
	}
}
