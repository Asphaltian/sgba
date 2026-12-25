using System.IO;

namespace Emulotl.Switch;

public sealed class StreamFile( Stream stream ) : ReadOnlyFile
{
	public override long Length => stream.Length;

	public override int Read( long offset, Span<byte> target )
	{
		lock ( stream )
		{
			stream.Position = offset;
			return stream.ReadAtLeast( target, target.Length, false );
		}
	}

	public override void Close() => stream.Dispose();
}
