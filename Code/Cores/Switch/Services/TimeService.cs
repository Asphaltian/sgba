namespace Emulotl.Switch;

public sealed class TimeService( SystemClock clock ) : Service
{
	private const uint DifferentSource = 116 | 102 << 9;
	private const uint NotFound = 116 | 200 << 9;
	private const uint InitialYear = 2019;
	private const long NanosecondsPerSecond = 1_000_000_000;

	public override uint Handle( IpcCall call )
	{
		switch ( call.Command )
		{
			case 0:
			case 1:
			case 4:
			case 5:
				return Open( call, new ClockService( clock ) );
			case 2:
				return Open( call, new SteadyClockService( clock ) );
			case 3:
				return Open( call, new TimeZoneService( clock ) );
			case 20:
				return Give( call, clock.Shared );
			case 100:
				return Reply( call, true );
			case 102:
				return Reply( call, InitialYear );
			case 200:
				return Reply( call, true );
			case 201:
				Span<byte> updated = stackalloc byte[SystemClock.PointSize];
				updated.Clear();
				call.Write( updated, 8 );
				return 0;
			case 300:
				return CalculatePoint( call );
			case 400:
			case 401:
				return TakeSnapshot( call );
			case 500:
				return CompareUserClocks( call );
			case 501:
				return CompareSnapshots( call );
			default:
				return Unsupported( call );
		}
	}

	private uint CalculatePoint( IpcCall call )
	{
		ReadOnlySpan<byte> context = call.ReadData( SystemClock.ContextSize, 8 );
		if ( new Guid( context[16..] ) != clock.Source )
			return DifferentSource;

		call.Write( BitConverter.ToInt64( context ) );
		return 0;
	}

	private uint TakeSnapshot( IpcCall call )
	{
		byte type = call.ReadByte();
		Span<byte> user = stackalloc byte[SystemClock.ContextSize];
		Span<byte> network = stackalloc byte[SystemClock.ContextSize];
		if ( call.Command == 401 )
		{
			call.ReadData( SystemClock.ContextSize, 8 ).CopyTo( user );
			call.ReadData( SystemClock.ContextSize, 8 ).CopyTo( network );
		}
		else
		{
			clock.WriteContext( user );
			clock.WriteContext( network );
		}

		ClockSnapshot snapshot = new();
		uint result = snapshot.Take( clock, user, network, type );
		if ( result == 0 )
			call.WriteBytes( call.Received( 0 ), snapshot.Data );
		return result;
	}

	private static uint CompareUserClocks( IpcCall call )
	{
		ClockSnapshot first = new( call.ReadBytes( call.Sent( 0 ) ) );
		ClockSnapshot second = new( call.ReadBytes( call.Sent( 1 ) ) );
		bool isUnchanged = first.UserSource != second.UserSource || first.IsCorrected && second.IsCorrected;
		return Reply( call, isUnchanged ? 0ul : (ulong)((first.UserOffset - second.UserOffset) * NanosecondsPerSecond) );
	}

	private static uint CompareSnapshots( IpcCall call )
	{
		ClockSnapshot first = new( call.ReadBytes( call.Sent( 0 ) ) );
		ClockSnapshot second = new( call.ReadBytes( call.Sent( 1 ) ) );
		if ( first.SteadySource == second.SteadySource )
			return Reply( call, (ulong)((second.SteadySeconds - first.SteadySeconds) * NanosecondsPerSecond) );
		if ( first.NetworkTime == 0 || second.NetworkTime == 0 )
			return NotFound;

		return Reply( call, (ulong)((second.NetworkTime - first.NetworkTime) * NanosecondsPerSecond) );
	}
}

public sealed class ClockService( SystemClock clock ) : Service
{
	public override uint Handle( IpcCall call )
	{
		switch ( call.Command )
		{
			case 0:
				call.Write( clock.Now );
				return 0;
			case 2:
				Span<byte> context = stackalloc byte[SystemClock.ContextSize];
				clock.WriteContext( context );
				call.Write( context, 8 );
				return 0;
			default:
				return Unsupported( call );
		}
	}
}

public sealed class SteadyClockService( SystemClock clock ) : Service
{
	public override uint Handle( IpcCall call )
	{
		switch ( call.Command )
		{
			case 0:
				Span<byte> point = stackalloc byte[SystemClock.PointSize];
				clock.WritePoint( point );
				call.Write( point, 8 );
				return 0;
			case 2:
			case 200:
				return Reply( call, 0ul );
			case 100:
				return Reply( call, 0u );
			case 101:
				return Reply( call, false );
			default:
				return Unsupported( call );
		}
	}
}
