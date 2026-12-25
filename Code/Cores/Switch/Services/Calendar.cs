using System.Buffers.Binary;
using System.Text;

namespace Emulotl.Switch;

public static class Calendar
{
	public const int DateSize = 8;
	public const int DetailsSize = 24;
	public const int ZoneNameSize = 8;
	public const uint OutOfRange = 116 | 902 << 9;

	public static bool IsInRange( long seconds ) => seconds >= DateTimeOffset.MinValue.ToUnixTimeSeconds() && seconds <= DateTimeOffset.MaxValue.ToUnixTimeSeconds();

	public static void Write( long seconds, int offset, string zone, Span<byte> date, Span<byte> details )
	{
		DateTimeOffset time = DateTimeOffset.FromUnixTimeSeconds( seconds + offset );
		BinaryPrimitives.WriteUInt16LittleEndian( date, (ushort)time.Year );
		date[2] = (byte)time.Month;
		date[3] = (byte)time.Day;
		date[4] = (byte)time.Hour;
		date[5] = (byte)time.Minute;
		date[6] = (byte)time.Second;
		date[7] = 0;

		details[..DetailsSize].Clear();
		BinaryPrimitives.WriteInt32LittleEndian( details, (int)time.DayOfWeek );
		BinaryPrimitives.WriteInt32LittleEndian( details[4..], time.DayOfYear - 1 );
		Encoding.ASCII.GetBytes( zone, details.Slice( 8, ZoneNameSize ) );
		BinaryPrimitives.WriteInt32LittleEndian( details[20..], offset );
	}
}
