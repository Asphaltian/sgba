using System.Diagnostics;
using System.Numerics;
using System.Threading;

namespace Emulotl.Switch;

public sealed partial class Kernel
{
	private const double FollowMilliseconds = 14.5;
	private const long LateCycles = 4 * SliceCycles;
	private const long LagCycles = 10 * SliceCycles;
	private const long LongestOverrun = 4;

	private static readonly long _frameTicks = Stopwatch.Frequency * CyclesPerFrame / CyclesPerSecond;

	private readonly CodeLane[] _lanes = new CodeLane[CoreCount];
	private int _mainPriority;
	private long _followedFrom;
	private long _followedSince;
	private long _startedAt;
	private long _overrun;
	private long _cyclesPerInstruction = 1;
	private int _ownCore;
	private bool _isOwnBusy;

	public long Now => Interlocked.Read( ref _now );
	public double Lead => Code.Recompiler.Immediate ? double.PositiveInfinity : GetLead( Time );

	private bool IsBackground( GuestThread thread ) => thread.Priority > _mainPriority;

	private bool IsParallel( GuestThread thread, int core ) => (core != _ownCore || IsBackground( thread )) && !Code.Recompiler.Immediate;

	private double GetLead( long time ) => (time - _followedFrom) * FollowMilliseconds / CyclesPerFrame - Stopwatch.GetElapsedTime( _followedSince ).TotalMilliseconds;

	private void StartFollowing()
	{
		_startedAt = Stopwatch.GetTimestamp();
		_followedFrom = _now;
		_followedSince = _startedAt - Math.Min( _overrun, _frameTicks );
		_cyclesPerInstruction = Code.Recompiler.Immediate ? 1 : Math.Max( _overrun / _frameTicks, 1 );
	}

	private void StopFollowing()
		=> _overrun = Math.Clamp( _overrun + Stopwatch.GetTimestamp() - _startedAt - _frameTicks, 0, LongestOverrun * _frameTicks );

	private bool IsLate( long time ) => GetLead( time ) < 0;

	private bool MustFollow( CodeLane lane, long until ) => IsBackground( lane.Thread ) ? !IsLate( until ) : !_isOwnBusy || until - lane.Until > LagCycles;

	private void StartLane( GuestThread thread, int core, long until )
	{
		bool isBackground = IsBackground( thread );
		long budget = isBackground && IsLate( _now ) ? LateCycles : until - _clocks[core];
		_lanes[core].Start( thread, _clocks[core], budget, isBackground ? 1 : _cyclesPerInstruction );
	}

	private void StartLanes( long until )
	{
		_isOwnBusy = false;
		_ownCore = 0;
		while ( _ownCore < CoreCount && (_readyMask[_ownCore] == 0 || BitOperations.TrailingZeroCount( _readyMask[_ownCore] ) > _mainPriority) )
			_ownCore++;

		for ( int core = 0; core < CoreCount; core++ )
		{
			if ( core != _ownCore && _readyMask[core] != 0 )
				RunCore( core, until );
		}
	}

	private bool FollowLanes( long until )
	{
		bool isBusy = false;
		bool isFollowing = true;
		while ( isFollowing && !HasExited )
		{
			isFollowing = false;
			foreach ( CodeLane lane in _lanes )
			{
				if ( lane.Thread is null )
					continue;

				isBusy = true;
				if ( lane.IsRunning )
				{
					isFollowing |= MustFollow( lane, until );
				}
				else if ( lane.HasReached( until ) )
				{
					Collect( lane );
					RunCore( lane.Core, until );
					isFollowing = true;
				}
			}
		}

		return isBusy;
	}

	private void Recall( CodeLane lane )
	{
		lane.Park();
		Collect( lane );
	}

	private void Collect( CodeLane lane )
	{
		int core = _core;
		_core = lane.Core;
		GuestThread thread = lane.Take();
		thread.ReadyTime = thread.Cpu.Time;
		thread.RunningTime += lane.Used;
		if ( thread.Cpu.PendingCall >= 0 )
			_clocks[_core] = Math.Max( _clocks[_core], thread.ReadyTime );
		Finish( thread );
		_core = core;
	}

	private void ParkLanes()
	{
		foreach ( CodeLane lane in _lanes )
			lane.Park();
	}

	private void ClearCode()
	{
		ParkLanes();
		Code.Clear();
	}

	public void Stop()
	{
		HasExited = true;
		ParkLanes();
	}
}
