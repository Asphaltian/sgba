using System.Buffers.Binary;
using System.IO;

namespace Emulotl.Switch;

public static class NroAssets
{
	private const uint AssetMagic = 0x54455341;
	private const int ProgramHeaderSize = 0x80;
	private const int ProgramSizeOffset = 0x18;
	private const int HeaderSize = 0x38;
	private const int IconOffset = 0x08;
	private const int ControlOffset = 0x18;
	private const int MaximumSize = 0x100000;

	public static ProgramAssets Read( Stream stream )
	{
		byte[] program = ReadSection( stream, 0, ProgramHeaderSize );
		if ( program == null || BinaryPrimitives.ReadUInt32LittleEndian( program.AsSpan( 0x10 ) ) != NroImage.Magic )
			return null;

		long start = BinaryPrimitives.ReadUInt32LittleEndian( program.AsSpan( ProgramSizeOffset ) );
		byte[] header = ReadSection( stream, start, HeaderSize );
		if ( header == null || BinaryPrimitives.ReadUInt32LittleEndian( header ) != AssetMagic )
			return null;

		byte[] control = ReadAsset( stream, start, header.AsSpan( ControlOffset ) ) ?? [];
		return ControlData.Read( control, ReadAsset( stream, start, header.AsSpan( IconOffset ) ) );
	}

	private static byte[] ReadAsset( Stream stream, long start, ReadOnlySpan<byte> location )
	{
		ulong offset = BinaryPrimitives.ReadUInt64LittleEndian( location );
		ulong size = BinaryPrimitives.ReadUInt64LittleEndian( location[8..] );
		return size is 0 or > MaximumSize || offset > int.MaxValue ? null : ReadSection( stream, start + (long)offset, (int)size );
	}

	private static byte[] ReadSection( Stream stream, long offset, int size )
	{
		if ( offset + size > stream.Length )
			return null;

		byte[] data = new byte[size];
		stream.Position = offset;
		stream.ReadExactly( data );
		return data;
	}
}
