using System.Collections.Concurrent;

namespace Emulotl.Switch;

public readonly record struct SampleTest( ulong Address, int First, int Count );

public sealed class SampleCounter
{
	public const int Capacity = 1 << 14;
	public const string Buffer = "SampleCounts";

	private const ulong Visible = 1;
	private const int KeptPlans = 16;

	private readonly ConcurrentDictionary<ulong, (long Plan, ulong Value)> _results = new();
	private FramePlan _plan;
	private long _number;
	private int _first;
	private int _count;
	private bool _isReported;
	private bool _isUnknown;

	public void Reset()
	{
		_count = 0;
		_isReported = false;
		_isUnknown = false;
	}

	public void Skip() => _isUnknown = true;

	public bool TryAdd( FramePlan plan, out int slot )
	{
		slot = plan.SampleSlots;
		if ( slot == Capacity || _count > 0 && !IsCurrent( plan ) )
			return false;

		if ( _count == 0 )
			(_plan, _number, _first) = (plan, plan.Number, slot);
		if ( _count == 0 || _isReported )
		{
			_count++;
			_isReported = false;
			plan.SampleSlots++;
		}

		slot = _first + _count - 1;
		return true;
	}

	public ulong Report( FramePlan plan, ulong address )
	{
		if ( _isUnknown || _count > 0 && !IsCurrent( plan ) )
			return Visible;
		if ( _count == 0 )
			return 0;

		_isReported = true;
		plan.Tests.Add( new SampleTest( address, _first, _count ) );
		return _results.TryGetValue( address, out var result ) && plan.Number - result.Plan <= KeptPlans ? result.Value : Visible;
	}

	public void Take( long plan, ReadOnlySpan<SampleTest> tests, ReadOnlySpan<uint> counts )
	{
		foreach ( SampleTest test in tests )
		{
			ulong value = 0;
			foreach ( uint count in counts.Slice( test.First, test.Count ) )
				value += count;
			_results[test.Address] = (plan, value);
		}
	}

	private bool IsCurrent( FramePlan plan ) => plan == _plan && plan?.Number == _number;
}
