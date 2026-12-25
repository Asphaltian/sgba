using System.Buffers.Binary;

namespace Emulotl.Switch;

public static class GameCard
{
	private const uint Magic = 0x44414548;
	private const int KeyAreaSize = 0x1000;
	private const int MagicOffset = 0x100;
	private const int RootOffset = 0x130;
	private const string GamePartition = "secure";

	public static PartitionFile Open( IFileContent source )
	{
		long start = IsHeader( source, KeyAreaSize ) ? KeyAreaSize : 0;
		if ( start == 0 && !IsHeader( source, 0 ) )
			return null;

		start += BinaryPrimitives.ReadInt64LittleEndian( FileReading.Read( source, start + RootOffset, sizeof( long ) ) );
		return new PartitionFile( new FileSection( source, start, source.Length - start ) ).Find( GamePartition ) is { } files ? new PartitionFile( files ) : null;
	}

	private static bool IsHeader( IFileContent source, long start )
	{
		Span<byte> magic = stackalloc byte[sizeof( uint )];
		return source.Read( start + MagicOffset, magic ) == magic.Length && BinaryPrimitives.ReadUInt32LittleEndian( magic ) == Magic;
	}
}
