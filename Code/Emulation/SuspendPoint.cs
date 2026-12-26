using System.Buffers.Binary;
using System.IO;

namespace Emulotl;

public static class SuspendPoint
{
	private const int HeaderSize = sizeof( uint ) + sizeof( long );

	public static void WriteHeader( BinaryWriter writer, uint magic, byte[] screenshot, int screenshotSize )
	{
		writer.Write( magic );
		writer.Write( DateTime.UtcNow.Ticks );
		if ( screenshot?.Length == screenshotSize )
			writer.Write( screenshot );
		else
			WriteEmpty( writer, screenshotSize );
	}

	private static void WriteEmpty( BinaryWriter writer, int size )
	{
		Span<byte> empty = stackalloc byte[1024];
		empty.Clear();
		for ( ; size > 0; size -= empty.Length )
			writer.Write( empty[..Math.Min( size, empty.Length )] );
	}

	public static int ReadHeader( byte[] data, uint magic, int screenshotSize )
	{
		if ( !HasHeader( data, magic, screenshotSize ) )
			throw new InvalidOperationException( "Invalid suspend point." );

		return HeaderSize + screenshotSize;
	}

	public static byte[] ReadScreenshot( byte[] data, uint magic, int screenshotSize )
	{
		return HasHeader( data, magic, screenshotSize ) ? data.AsSpan( HeaderSize, screenshotSize ).ToArray() : null;
	}

	public static DateTime? ReadTimestamp( byte[] data, uint magic )
	{
		if ( !HasHeader( data, magic, 0 ) )
			return null;

		long ticks = BinaryPrimitives.ReadInt64LittleEndian( data.AsSpan( sizeof( uint ) ) );
		return new DateTime( ticks, DateTimeKind.Utc ).ToLocalTime();
	}

	private static bool HasHeader( byte[] data, uint magic, int screenshotSize )
	{
		return data != null && data.Length >= HeaderSize + screenshotSize && BinaryPrimitives.ReadUInt32LittleEndian( data ) == magic;
	}
}
