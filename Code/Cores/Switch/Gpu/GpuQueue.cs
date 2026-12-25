using System.Collections.Concurrent;
using System.Diagnostics;
using System.Threading;

namespace Emulotl.Switch;

public sealed class GpuQueue( GuestMemory memory )
{
	public const int FramesAhead = 8;

	private const int WaitMilliseconds = 1;
	private const int JobsPerTask = 32;

	[SkipHotload] private readonly ConcurrentQueue<GpuJob> _jobs = new();
	[SkipHotload] private readonly SemaphoreSlim _finished = new( 0 );
	private GpuJob _last;
	private Exception _failure;
	private int _workers;
	private int _isRunning;
	private int _isAwaited;

	public void Enqueue( GpuJob job )
	{
		ThrowFailure();
		job.Begin();
		_last = job;
		_jobs.Enqueue( job );
		StartWorker();
	}

	public bool TryWait( GpuJob job, double milliseconds )
	{
		if ( job.IsDone || milliseconds <= 0 )
			return job.IsDone;

		long since = Stopwatch.GetTimestamp();
		memory.SafePoints[0].EnterSafeRegion();
		while ( !job.IsDone && Stopwatch.GetElapsedTime( since ).TotalMilliseconds < milliseconds ) { }
		memory.SafePoints[0].LeaveSafeRegion();
		return job.IsDone;
	}

	public void Wait( GpuJob job )
	{
		if ( !job.IsDone )
			Complete( job );
		ThrowFailure();
	}

	public void Stop()
	{
		Interlocked.CompareExchange( ref _failure, new OperationCanceledException(), null );
		if ( _last is not null )
			Complete( _last );
	}

	private void Complete( GpuJob job )
	{
		memory.SafePoints[0].EnterSafeRegion();
		Interlocked.Exchange( ref _isAwaited, 1 );
		while ( !job.IsDone )
		{
			if ( !TryRunNext() )
				_finished.Wait( WaitMilliseconds );
		}

		Interlocked.Exchange( ref _isAwaited, 0 );
		memory.SafePoints[0].LeaveSafeRegion();
		if ( !_jobs.IsEmpty )
			StartWorker();
	}

	private void ThrowFailure()
	{
		if ( Interlocked.CompareExchange( ref _failure, null, null ) is { } failure )
			throw failure is OperationCanceledException ? new OperationCanceledException( failure.Message, failure ) : new InvalidOperationException( failure.Message, failure );
	}

	private void StartWorker()
	{
		if ( Interlocked.Increment( ref _workers ) == 1 )
			_ = GameTask.RunInThreadAsync( Work );
		else
			Interlocked.Decrement( ref _workers );
	}

	private void Work()
	{
		for ( int i = 0; i < JobsPerTask && !_jobs.IsEmpty && TryRunNext(); i++ ) { }

		Interlocked.Decrement( ref _workers );
		if ( !_jobs.IsEmpty && Interlocked.CompareExchange( ref _isRunning, 0, 0 ) == 0 )
			StartWorker();
	}

	private bool TryRunNext()
	{
		if ( Interlocked.CompareExchange( ref _isRunning, 1, 0 ) != 0 )
			return false;

		if ( _jobs.TryDequeue( out GpuJob job ) )
			Run( job );
		Interlocked.Exchange( ref _isRunning, 0 );
		if ( Interlocked.CompareExchange( ref _isAwaited, 0, 0 ) != 0 )
			_finished.Release();
		return true;
	}

	private void Run( GpuJob job )
	{
		try
		{
			if ( _failure is null )
				job.Run();
		}
		catch ( Exception failure )
		{
			EmuLog.Write( LogCategory.Video, LogLevel.Error, $"GPU command failed: {failure.Message}\n{failure.StackTrace}" );
			Interlocked.CompareExchange( ref _failure, failure, null );
		}
		finally
		{
			job.Finish();
		}
	}
}
