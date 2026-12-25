namespace Emulotl.Switch;

public sealed class FileSection( IFileContent source, long start, long length ) : ReadOnlyFile
{
	public override long Length => length;

	public override int Read( long offset, Span<byte> target )
	{
		long left = length - offset;
		if ( left <= 0 )
			return 0;

		return source.Read( start + offset, left < target.Length ? target[..(int)left] : target );
	}
}
