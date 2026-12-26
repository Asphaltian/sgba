using System.Collections.Concurrent;
using System.Threading;

namespace Emulotl.Switch;

public enum PlanScope
{
	Taken,
	Unposted,
	All,
}

public sealed class PlanQueue
{
	public const int PlanCount = 8;
	public const int TransientWords = PlanCount * FramePlan.Capacity;

	private readonly object _lock = new();
	private readonly Queue<FramePlan> _free = new();
	private readonly Queue<FramePlan> _ready = new();
	private readonly SemaphoreSlim _completed = new( 0 );
	private long _number;
	private long _frame = 1;
	private long _posted;
	private long _taken;
	private int _merged;
	private long _playedFrame;
	private volatile bool _isBacklogged;
	private volatile bool _isHolding;
	private bool _isClosed;

	public Action Blocked { get; set; }
	public SampleCounter Samples { get; } = new();
	public List<ProgramBatch> StoredBatches { get; } = new();
	public Queue<ProgramBatch> Merges { get; } = new();
	public bool IsBacklogged { get => _isBacklogged; set => _isBacklogged = value; }
	public bool IsHolding { get => _isHolding; set => _isHolding = value; }
	public long PlayedFrame { get => Interlocked.Read( ref _playedFrame ); set => Interlocked.Exchange( ref _playedFrame, value ); }
	public ConcurrentQueue<ProgramBatch> NewBatches { get; } = new();

	public PlanQueue()
	{
		for ( int i = 0; i < PlanCount; i++ )
			_free.Enqueue( new FramePlan( i * FramePlan.Capacity ) );
	}

	public FramePlan Take()
	{
		while ( true )
		{
			lock ( _lock )
			{
				if ( _isClosed )
					throw new OperationCanceledException();
				if ( _free.TryDequeue( out FramePlan plan ) )
				{
					plan.Number = ++_number;
					return plan;
				}
			}

			Blocked();
			_completed.Wait( 1 );
		}
	}

	public void Wait( SurfaceRead read )
	{
		while ( !read.IsDone )
		{
			lock ( _lock )
			{
				if ( _isClosed )
					throw new OperationCanceledException();
			}

			Blocked();
			_completed.Wait( 1 );
		}
	}

	public void AddMerged() => Interlocked.Increment( ref _merged );

	public int TakeMerged() => Interlocked.Exchange( ref _merged, 0 );

	public void Close()
	{
		lock ( _lock )
			_isClosed = true;
	}

	public void Submit( FramePlan plan )
	{
		plan.Finish();
		lock ( _lock )
		{
			plan.Frame = _frame;
			_ready.Enqueue( plan );
		}
	}

	public void EndFrame()
	{
		lock ( _lock )
			_frame++;
	}

	public void PostFrame()
	{
		lock ( _lock )
			_posted++;
	}

	public void TakeFrame()
	{
		lock ( _lock )
			_taken = Math.Min( _taken + 1, _posted );
	}

	public bool TryPeek( PlanScope scope, out FramePlan plan )
	{
		lock ( _lock )
		{
			return _ready.TryPeek( out plan ) && scope switch
			{
				PlanScope.Taken => plan.Frame < _taken,
				PlanScope.Unposted => plan.Frame < _taken || plan.Frame >= _posted,
				_ => true,
			};
		}
	}

	public void Complete( FramePlan plan )
	{
		plan.Clear();
		lock ( _lock )
		{
			_ready.Dequeue();
			_free.Enqueue( plan );
		}

		_completed.Release();
	}
}
