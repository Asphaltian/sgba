namespace Emulotl.Switch;

public sealed class SyncDevice( Kernel kernel, SyncPoints points ) : DriverDevice
{
	private const int EventCount = 64;
	private const uint EventMask = 0xFFFF;

	private readonly SyncEvent[] _events = new SyncEvent[EventCount];

	public override uint Control( uint request, Span<byte> data, ReadOnlySpan<byte> input, Span<byte> output )
	{
		uint first = Read( data, 0 );
		switch ( request & 0xFFFF )
		{
			case 0x0014:
				if ( first >= SyncPoints.Count )
					return DriverResult.BadParameter;
				Write( data, 4, points.Get( first ) );
				return DriverResult.Success;
			case 0x0015:
				if ( first >= SyncPoints.Count )
					return DriverResult.BadParameter;
				points.Increment( first );
				return DriverResult.Success;
			case 0x0016:
				return first < SyncPoints.Count && points.IsReached( first, Read( data, 4 ) ) ? DriverResult.Success : DriverResult.Timeout;
			case 0x001B:
				return DriverResult.BadParameter;
			case 0x001C:
				return Cancel( first & EventMask );
			case 0x001D:
				return Wait( data, FindFree(), true );
			case 0x001E:
				return Wait( data, (int)(Read( data, 12 ) & EventMask), false );
			case 0x001F:
				if ( first >= EventCount )
					return DriverResult.BadParameter;
				_events[first] ??= new SyncEvent( kernel );
				return DriverResult.Success;
			case 0x0020:
				if ( first >= EventCount || _events[first] == null )
					return DriverResult.BadParameter;
				Cancel( first );
				_events[first] = null;
				return DriverResult.Success;
			default:
				return Unsupported( request );
		}
	}

	public override KernelEvent GetEvent( uint id ) => (id & EventMask) < EventCount ? _events[id & EventMask]?.Signal : null;

	private uint Cancel( uint index )
	{
		if ( index >= EventCount || _events[index] is not { } sync )
			return DriverResult.BadParameter;

		points.Cancel( sync.Reached );
		sync.IsWaiting = false;
		return DriverResult.Success;
	}

	private int FindFree()
	{
		for ( int i = 0; i < EventCount; i++ )
		{
			if ( _events[i] is not { IsWaiting: true } )
				return i;
		}

		return EventCount;
	}

	private uint Wait( Span<byte> data, int index, bool isTagged )
	{
		uint id = Read( data, 0 );
		uint threshold = Read( data, 4 );
		if ( id >= SyncPoints.Count || index >= EventCount )
			return DriverResult.BadParameter;

		if ( points.IsReached( id, threshold ) )
		{
			Write( data, 12, points.Get( id ) );
			return DriverResult.Success;
		}

		if ( Read( data, 8 ) == 0 )
			return DriverResult.Timeout;

		SyncEvent sync = _events[index] ??= new SyncEvent( kernel );
		if ( sync.IsWaiting )
			return DriverResult.BadParameter;

		sync.Signal.Clear();
		sync.IsWaiting = true;
		Write( data, 12, isTagged ? id << 16 & 0xFFF0000 | 1u << 28 | (uint)index : id << 4 | (uint)index );
		points.Wait( id, threshold, sync.Reached );
		return DriverResult.Timeout;
	}

	private sealed class SyncEvent
	{
		public readonly KernelEvent Signal;
		public readonly Action Reached;
		public bool IsWaiting;

		public SyncEvent( Kernel kernel )
		{
			Signal = new KernelEvent( kernel );
			Reached = Finish;
		}

		private void Finish()
		{
			IsWaiting = false;
			Signal.Signal();
		}
	}
}
