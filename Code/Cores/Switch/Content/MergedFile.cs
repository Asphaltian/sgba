using System.Buffers.Binary;

namespace Emulotl.Switch;

public sealed class MergedFile( IFileContent game, IFileContent update, long length, PatchTable table ) : ReadOnlyFile
{
	public const int EntrySize = 20;

	public override long Length => length;

	public override int Read( long offset, Span<byte> target )
	{
		int total = (int)Math.Clamp( length - offset, 0, target.Length );
		for ( int at = 0; at < total; )
		{
			int index = table.Find( offset + at );
			int count = (int)Math.Min( total - at, table.GetEnd( index ) - offset - at );
			ReadOnlySpan<byte> entry = table.GetEntry( index );
			IFileContent source = BinaryPrimitives.ReadInt32LittleEndian( entry[16..] ) == 0 ? game : update;
			long place = BinaryPrimitives.ReadInt64LittleEndian( entry[8..] ) + offset + at - table.GetStart( index );
			int read = source.Read( place, target.Slice( at, count ) );
			at += read;
			if ( read < count )
				return at;
		}

		return total;
	}
}
