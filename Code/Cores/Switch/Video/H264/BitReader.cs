using System.Buffers.Binary;
using System.IO;
using System.Numerics;

namespace Emulotl.Switch;

public sealed class BitReader
{
	private const int Padding = 16;

	private byte[] _data = new byte[4096];
	private int _length;

	public int Position { get; set; }
	public int End { get; private set; }
	public byte[] Data => _data;
	public bool HasMore => Position < End;

	public void Load( ReadOnlySpan<byte> unit )
	{
		if ( _data.Length < unit.Length + Padding )
			_data = new byte[unit.Length * 2 + Padding];

		_length = 0;
		int zeros = 0;
		foreach ( byte value in unit )
		{
			if ( zeros >= 2 && value == 3 )
			{
				zeros = 0;
				continue;
			}

			zeros = value == 0 ? zeros + 1 : 0;
			_data[_length++] = value;
		}

		_data.AsSpan( _length, Padding ).Clear();
		while ( _length > 0 && _data[_length - 1] == 0 )
			_length--;

		Position = 0;
		End = _length == 0 ? 0 : _length * 8 - 1 - BitOperations.TrailingZeroCount( _data[_length - 1] );
	}

	public uint Peek()
	{
		if ( Position > _length * 8 + 32 )
			throw new InvalidDataException( "The slice ended too early" );
		return (uint)(BinaryPrimitives.ReadUInt64BigEndian( _data.AsSpan( Position >> 3, 8 ) ) << (Position & 7) >> 32);
	}

	public int Read( int count )
	{
		if ( count == 0 )
			return 0;

		uint value = Peek() >> 32 - count;
		Position += count;
		return (int)value;
	}

	public bool ReadFlag() => Read( 1 ) != 0;

	public int ReadUnsigned()
	{
		int zeros = BitOperations.LeadingZeroCount( Peek() );
		if ( zeros > 24 )
			throw new InvalidDataException( "Invalid number in the slice" );
		Position += zeros;
		return Read( zeros + 1 ) - 1;
	}

	public int ReadSigned()
	{
		int value = ReadUnsigned();
		return (value & 1) != 0 ? value + 1 >> 1 : -(value >> 1);
	}
}
