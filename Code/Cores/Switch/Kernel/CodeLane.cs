using System.Diagnostics;
using System.Threading;

namespace Emulotl.Switch;

public sealed class CodeLane( Kernel kernel, int core, CodeRunner runner, SafePoint safePoint )
{
	private const long StepCycles = 10_000;
	private const int SpinTicks = 2_000;
	private const int IdleMilliseconds = 20;
	private const int TaskMilliseconds = 250;

	[SkipHotload] private readonly SemaphoreSlim _started = new( 0 );
	private long _budget;
	private long _cyclesPerInstruction;
	private Exception _failure;
	private int _isRunning;
	private int _isParked;
	private int _isAsleep;
	private int _hasTask;

	public int Core => core;
	public GuestThread Thread { get; private set; }
	public long Used { get; private set; }
	public long Until { get; private set; }
	public long Time => Thread.Cpu.Time;
	public bool IsRunning => Interlocked.CompareExchange( ref _isRunning, 0, 0 ) != 0;

	public bool HasReached( long time ) => !IsRunning && Time <= time;

	public void Start( GuestThread thread, long time, long budget, long cyclesPerInstruction )
	{
		Thread = thread;
		thread.Lane = this;
		thread.Cpu.Deadline = time;
		thread.Cpu.Left = 0;
		thread.Cpu.PendingCall = -1;
		_budget = budget;
		Until = time + budget;
		_cyclesPerInstruction = cyclesPerInstruction;
		Interlocked.Exchange( ref _isParked, 0 );
		Interlocked.Exchange( ref _isRunning, 1 );
		if ( Interlocked.Exchange( ref _hasTask, 1 ) == 0 )
			_ = GameTask.RunInThreadAsync( Work );
		else if ( Interlocked.Exchange( ref _isAsleep, 0 ) != 0 )
			_started.Release();
	}

	public void Park()
	{
		Interlocked.Exchange( ref _isParked, 1 );
		while ( IsRunning ) { }
	}

	public GuestThread Take()
	{
		GuestThread thread = Thread;
		thread.Lane = null;
		Thread = null;
		if ( _failure is { } failure )
			throw new InvalidOperationException( failure.Message, failure );
		return thread;
	}

	private void Work()
	{
		long since = Stopwatch.GetTimestamp();
		while ( Stopwatch.GetElapsedTime( since ).TotalMilliseconds < TaskMilliseconds && WaitForThread() )
			Run();

		Interlocked.Exchange( ref _hasTask, 0 );
		if ( IsRunning && Interlocked.Exchange( ref _hasTask, 1 ) == 0 )
			_ = GameTask.RunInThreadAsync( Work );
	}

	private bool WaitForThread()
	{
		long since = Stopwatch.GetTimestamp();
		while ( Stopwatch.GetTimestamp() - since < SpinTicks )
		{
			if ( IsRunning )
				return true;
		}

		Interlocked.Exchange( ref _isAsleep, 1 );
		if ( !IsRunning )
			_started.Wait( IdleMilliseconds );
		Interlocked.Exchange( ref _isAsleep, 0 );
		return IsRunning;
	}

	private void Run()
	{
		ArmThread cpu = Thread.Cpu;
		long left = _budget;
		safePoint.LeaveSafeRegion();
		try
		{
			do
			{
				long step = Math.Max( Math.Min( left, StepCycles ) / _cyclesPerInstruction, 1 );
				long start = Math.Max( cpu.Time, kernel.Now );
				cpu.Deadline = start + step;
				cpu.Left = step;
				runner.Run( cpu );
				long used = (step - cpu.Left) * _cyclesPerInstruction;
				cpu.Deadline = start + used + cpu.Left;
				left -= used;
				safePoint.Pass();
			}
			while ( left > 0 && cpu.PendingCall < 0 && cpu.CodeWritten == ulong.MaxValue && Interlocked.CompareExchange( ref _isParked, 0, 0 ) == 0 );
		}
		catch ( Exception failure )
		{
			_failure = failure;
		}

		safePoint.EnterSafeRegion();
		Used = _budget - left;
		Interlocked.Exchange( ref _isRunning, 0 );
	}
}
