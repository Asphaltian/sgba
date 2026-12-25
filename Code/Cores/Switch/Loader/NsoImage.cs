using System.Buffers.Binary;
using System.IO;

namespace Emulotl.Switch;

public sealed class NsoImage
{
	private const uint Magic = 0x304F534E;

	private readonly byte[] _data;

	public Segment Text { get; }
	public Segment ReadOnly { get; }
	public Segment Writable { get; }
	public int BssSize { get; }
	public ReadOnlySpan<byte> Id => _data.AsSpan( 0x40, 0x20 );

	public readonly record struct Segment( int Address, byte[] Data );

	public NsoImage( byte[] data )
	{
		_data = data;
		if ( Read( 0 ) != Magic )
			throw new InvalidDataException( "A game module is damaged" );

		Text = ReadSegment( 0 );
		ReadOnly = ReadSegment( 1 );
		Writable = ReadSegment( 2 );
		BssSize = Read( 0x3C );
	}

	private int Read( int offset ) => BinaryPrimitives.ReadInt32LittleEndian( _data.AsSpan( offset ) );

	private Segment ReadSegment( int index )
	{
		int header = 0x10 + index * 0x10;
		ReadOnlySpan<byte> source = _data.AsSpan( Read( header ), Read( 0x60 + index * 4 ) );
		byte[] target = new byte[Read( header + 8 )];
		if ( (Read( 0x0C ) >> index & 1) != 0 )
			Lz4.Decode( source, target );
		else
			source[..target.Length].CopyTo( target );
		return new Segment( Read( header + 4 ), target );
	}
}
