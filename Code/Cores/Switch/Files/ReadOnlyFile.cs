namespace Emulotl.Switch;

public abstract class ReadOnlyFile : IFileContent
{
	public abstract long Length { get; }

	public abstract int Read( long offset, Span<byte> target );

	public void Write( long offset, ReadOnlySpan<byte> source ) { }

	public void SetLength( long length ) { }

	public void Flush() { }

	public virtual void Close() { }
}
