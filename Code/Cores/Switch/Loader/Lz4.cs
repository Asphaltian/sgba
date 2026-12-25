using System.Buffers.Binary;

namespace Emulotl.Switch;

public static class Lz4
{
	private const int LongLength = 15;
	private const int ShortestMatch = 4;

	public static void Decode( ReadOnlySpan<byte> source, Span<byte> target )
	{
		int from = 0;
		int to = 0;
		while ( from < source.Length )
		{
			int token = source[from++];
			int literals = ReadLength( source, ref from, token >> 4 );
			source.Slice( from, literals ).CopyTo( target[to..] );
			from += literals;
			to += literals;
			if ( from >= source.Length )
				return;

			int distance = BinaryPrimitives.ReadUInt16LittleEndian( source[from..] );
			from += 2;
			int length = ReadLength( source, ref from, token & 15 ) + ShortestMatch;
			for ( int end = to + length; to < end; to++ )
				target[to] = target[to - distance];
		}
	}

	private static int ReadLength( ReadOnlySpan<byte> source, ref int at, int length )
	{
		if ( length != LongLength )
			return length;

		byte part;
		do
		{
			part = source[at++];
			length += part;
		}
		while ( part == byte.MaxValue );

		return length;
	}
}
