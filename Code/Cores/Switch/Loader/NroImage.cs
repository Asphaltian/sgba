using System.Buffers.Binary;
using System.IO;

namespace Emulotl.Switch;

public sealed class NroImage
{
	public const uint Magic = 0x304F524E;
	private const int HeaderSize = 0x80;

	private readonly byte[] _data;
	private readonly int _size;

	public (int Offset, int Size) Text { get; }
	public (int Offset, int Size) ReadOnly { get; }
	public (int Offset, int Size) Writable { get; }
	public int BssSize { get; }

	public ReadOnlySpan<byte> Id => _data.AsSpan( 0x40, 0x20 );
	public ReadOnlySpan<byte> Program => _data.AsSpan( 0, _size );

	public NroImage( byte[] data )
	{
		_data = data;
		if ( data.Length < HeaderSize || Read( 0x10 ) != Magic )
			throw new InvalidDataException( "This is not a Nintendo Switch homebrew program" );

		_size = (int)Read( 0x18 );
		Text = ((int)Read( 0x20 ), (int)Read( 0x24 ));
		ReadOnly = ((int)Read( 0x28 ), (int)Read( 0x2C ));
		Writable = ((int)Read( 0x30 ), (int)Read( 0x34 ));
		BssSize = (int)Read( 0x38 );
		if ( _size > data.Length || _size < HeaderSize )
			throw new InvalidDataException( "The homebrew program is cut off" );
	}

	private uint Read( int offset ) => BinaryPrimitives.ReadUInt32LittleEndian( _data.AsSpan( offset ) );
}
