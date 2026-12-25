using System.Buffers.Binary;

namespace Emulotl.Switch;

public sealed class PatchCounterFile( IFileContent source, AesCipher cipher, ulong nonce, long start, long length, PatchTable table ) : ReadOnlyFile
{
	public const int EntrySize = 16;

	private const ulong SecureMask = 0xFFFFFFFF00000000;

	public override long Length => length;

	public override int Read( long offset, Span<byte> target )
	{
		int total = (int)Math.Clamp( length - offset, 0, target.Length );
		for ( int at = 0; at < total; )
		{
			int index = table.Find( offset + at );
			int count = (int)Math.Min( total - at, table.GetEnd( index ) - offset - at );
			Span<byte> part = target.Slice( at, count );
			int read = source.Read( start + offset + at, part );
			ReadOnlySpan<byte> entry = table.GetEntry( index );
			if ( entry[8] == 0 )
				cipher.ApplyCounter( part[..read], nonce & SecureMask | BinaryPrimitives.ReadUInt32LittleEndian( entry[12..] ), start + offset + at );
			at += read;
			if ( read < count )
				return at;
		}

		return total;
	}
}
