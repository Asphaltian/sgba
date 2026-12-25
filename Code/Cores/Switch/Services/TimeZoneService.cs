using System.Buffers.Binary;
using System.Text;

namespace Emulotl.Switch;

public sealed class TimeZoneService( SystemClock clock ) : Service
{
	private const int NameSize = 0x24;
	private const int RuleSize = 0x4000;
	private const int TypeCountOffset = 4;
	private const int LetterCountOffset = 8;
	private const int TypeOffset = 9016;
	private const int LetterOffset = 11064;

	public override uint Handle( IpcCall call )
	{
		switch ( call.Command )
		{
			case 0:
				Span<byte> name = stackalloc byte[NameSize];
				name.Clear();
				Encoding.ASCII.GetBytes( clock.ZoneName, name );
				call.Write( name, 1 );
				return 0;
			case 1:
				return 0;
			case 2:
				return Reply( call, 1u );
			case 3:
				call.WriteBytes( call.Received( 0 ), Encoding.ASCII.GetBytes( clock.ZoneName.PadRight( NameSize, '\0' ) ) );
				return Reply( call, 1u );
			case 4:
				return WriteRule( call );
			case 100:
				return ToCalendar( call, ReadOffset( call ) );
			case 101:
				return ToCalendar( call, (int)clock.Offset.TotalSeconds );
			case 201:
				return ToTimestamp( call, ReadOffset( call ) );
			case 202:
				return ToTimestamp( call, (int)clock.Offset.TotalSeconds );
			default:
				return Unsupported( call );
		}
	}

	private uint WriteRule( IpcCall call )
	{
		byte[] rule = new byte[RuleSize];
		BinaryPrimitives.WriteInt32LittleEndian( rule.AsSpan( TypeCountOffset ), 1 );
		BinaryPrimitives.WriteInt32LittleEndian( rule.AsSpan( LetterCountOffset ), clock.ZoneName.Length + 1 );
		BinaryPrimitives.WriteInt32LittleEndian( rule.AsSpan( TypeOffset ), (int)clock.Offset.TotalSeconds );
		Encoding.ASCII.GetBytes( clock.ZoneName, rule.AsSpan( LetterOffset ) );
		call.WriteBytes( call.Received( 0 ), rule );
		return 0;
	}

	private static int ReadOffset( IpcCall call ) => (int)call.Memory.Read32( call.Sent( 0 ).Address + TypeOffset );

	private uint ToCalendar( IpcCall call, int offset )
	{
		long seconds = call.ReadInt64();
		if ( !Calendar.IsInRange( seconds + offset ) )
			return Calendar.OutOfRange;

		Span<byte> calendar = stackalloc byte[Calendar.DateSize + Calendar.DetailsSize];
		Calendar.Write( seconds, offset, clock.ZoneName, calendar, calendar[Calendar.DateSize..] );
		call.Write( calendar, 4 );
		return 0;
	}

	private static uint ToTimestamp( IpcCall call, int offset )
	{
		ReadOnlySpan<byte> fields = call.ReadData( 8, 2 );
		DateTimeOffset time = new DateTimeOffset( 1, 1, 1, 0, 0, 0, TimeSpan.Zero )
			.AddYears( BinaryPrimitives.ReadUInt16LittleEndian( fields ) - 1 )
			.AddMonths( fields[2] - 1 )
			.AddDays( fields[3] - 1 )
			.AddHours( fields[4] )
			.AddMinutes( fields[5] )
			.AddSeconds( fields[6] );
		IpcBuffer target = call.Received( 0 );
		if ( target.Size >= 8 )
			call.Memory.Write64( target.Address, (ulong)(time.ToUnixTimeSeconds() - offset) );
		return Reply( call, target.Size >= 8 ? 1u : 0u );
	}
}
