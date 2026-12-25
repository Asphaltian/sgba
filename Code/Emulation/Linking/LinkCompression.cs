using System.IO;
using System.IO.Compression;

namespace Emulotl;

internal static class LinkCompression
{
	public static byte[] Deflate( ReadOnlySpan<byte> prefix, ReadOnlySpan<byte> data, CompressionLevel level )
	{
		using var output = new MemoryStream();
		output.Write( prefix );
		using ( var deflate = new DeflateStream( output, level, leaveOpen: true ) )
			deflate.Write( data );
		return output.ToArray();
	}

	public static byte[] Inflate( byte[] data, int offset, int length )
	{
		var result = new byte[length];
		using var input = new MemoryStream( data, offset, data.Length - offset, false );
		using var deflate = new DeflateStream( input, CompressionMode.Decompress );
		deflate.ReadAtLeast( result, length, throwOnEndOfStream: false );
		return result;
	}
}
