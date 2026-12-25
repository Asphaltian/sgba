namespace Emulotl.Switch;

public sealed class MemoryFile( byte[] data, Action<ReadOnlySpan<byte>> save ) : IFileContent
{
	private byte[] _data = data;
	private int _length = data.Length;
	private bool _isChanged;

	public long Length => _length;

	public int Read( long offset, Span<byte> target )
	{
		if ( offset >= _length )
			return 0;

		int count = (int)Math.Min( target.Length, _length - offset );
		_data.AsSpan( (int)offset, count ).CopyTo( target );
		return count;
	}

	public void Write( long offset, ReadOnlySpan<byte> source )
	{
		if ( offset + source.Length > _length )
			SetLength( offset + source.Length );
		source.CopyTo( _data.AsSpan( (int)offset ) );
		_isChanged = true;
	}

	public void SetLength( long length )
	{
		int size = checked((int)length);
		if ( size > _data.Length )
			Array.Resize( ref _data, (int)Math.Max( size, Math.Min( _data.Length * 2L, Array.MaxLength ) ) );
		else if ( size < _length )
			Array.Clear( _data, size, _length - size );
		_length = size;
		_isChanged = true;
	}

	public void Flush()
	{
		if ( _isChanged )
			save?.Invoke( _data.AsSpan( 0, _length ) );
		_isChanged = false;
	}

	public void Close() => Flush();
}
