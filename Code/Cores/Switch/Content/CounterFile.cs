namespace Emulotl.Switch;

public sealed class CounterFile( IFileContent source, AesCipher cipher, ulong nonce, long start, long length ) : ReadOnlyFile
{
	public override long Length => length;

	public override int Read( long offset, Span<byte> target )
	{
		long left = length - offset;
		if ( left <= 0 )
			return 0;
		if ( left < target.Length )
			target = target[..(int)left];

		int count = source.Read( start + offset, target );
		cipher.ApplyCounter( target[..count], nonce, start + offset );
		return count;
	}
}
