using System.Buffers.Binary;

namespace Emulotl.Switch;

public ref struct ParcelReader
{
	private readonly ReadOnlySpan<byte> _data;
	private int _at;

	public ParcelReader( ReadOnlySpan<byte> data )
	{
		_data = data;
		_at = BinaryPrimitives.ReadInt32LittleEndian( data[4..] );
		ReadInt32();
		int length = ReadInt32();
		ReadBytes( (length + 1) * 2 );
	}

	public int ReadInt32() => BinaryPrimitives.ReadInt32LittleEndian( ReadBytes( 4 ) );

	public bool ReadBool() => ReadInt32() != 0;

	public ReadOnlySpan<byte> ReadBytes( int size )
	{
		ReadOnlySpan<byte> bytes = _data.Slice( _at, size );
		_at += size + 3 & ~3;
		return bytes;
	}

	public ReadOnlySpan<byte> ReadObject()
	{
		int size = ReadInt32();
		ReadInt32();
		return ReadBytes( size );
	}
}

public sealed class ParcelWriter
{
	private const int HeaderSize = 16;
	private const int Capacity = 0x400;

	private readonly byte[] _data = new byte[Capacity];
	private int _at = HeaderSize;

	public void Clear()
	{
		Array.Clear( _data );
		_at = HeaderSize;
	}

	public ReadOnlySpan<byte> Finish( int objectsSize = 0 )
	{
		BinaryPrimitives.WriteInt32LittleEndian( _data, _at - HeaderSize );
		BinaryPrimitives.WriteInt32LittleEndian( _data.AsSpan( 4 ), HeaderSize );
		BinaryPrimitives.WriteInt32LittleEndian( _data.AsSpan( 8 ), objectsSize );
		BinaryPrimitives.WriteInt32LittleEndian( _data.AsSpan( 12 ), _at );
		return _data.AsSpan( 0, _at + objectsSize );
	}

	public void Write( int value )
	{
		BinaryPrimitives.WriteInt32LittleEndian( _data.AsSpan( _at ), value );
		_at += 4;
	}

	public void Write( ReadOnlySpan<byte> value )
	{
		value.CopyTo( _data.AsSpan( _at ) );
		_at += value.Length + 3 & ~3;
	}

	public void WriteObject( ReadOnlySpan<byte> value )
	{
		Write( value.Length );
		Write( 0 );
		Write( value );
	}
}
