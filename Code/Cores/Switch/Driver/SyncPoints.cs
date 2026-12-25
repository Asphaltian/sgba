namespace Emulotl.Switch;

public sealed class SyncPoints
{
	public const int Count = 192;

	private readonly uint[] _values = new uint[Count];
	private readonly uint[] _maximums = new uint[Count];
	private readonly List<(uint Id, uint Threshold, Action Reached)> _waits = new();
	private readonly Dictionary<(string Module, uint Index), uint> _modulePoints = new();
	private uint _next = 1;

	public uint Allocate() => _next++;

	public uint GetModulePoint( string module, uint index )
	{
		if ( !_modulePoints.TryGetValue( (module, index), out uint point ) )
			point = _modulePoints[(module, index)] = Allocate();
		return point;
	}

	public uint Get( uint id ) => _values[id];

	public uint Reserve( uint id, uint count ) => _maximums[id] += count;

	public bool IsReached( uint id, uint threshold ) => (int)(_values[id] - threshold) >= 0;

	public void Increment( uint id )
	{
		_values[id]++;
		if ( (int)(_values[id] - _maximums[id]) > 0 )
			_maximums[id] = _values[id];

		for ( int i = _waits.Count - 1; i >= 0; i-- )
		{
			(uint waitId, uint threshold, Action reached) = _waits[i];
			if ( waitId != id || !IsReached( id, threshold ) )
				continue;

			_waits.RemoveAt( i );
			reached();
		}
	}

	public void Wait( uint id, uint threshold, Action reached )
	{
		if ( IsReached( id, threshold ) )
			reached();
		else
			_waits.Add( (id, threshold, reached) );
	}

	public void Cancel( Action reached ) => _waits.RemoveAll( wait => wait.Reached == reached );
}
