namespace Emulotl.Switch;

public interface IFileContent
{
	long Length { get; }

	int Read( long offset, Span<byte> target );

	void Write( long offset, ReadOnlySpan<byte> source );

	void SetLength( long length );

	void Flush();

	void Close();
}
