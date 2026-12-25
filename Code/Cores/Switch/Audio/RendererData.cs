using System.Buffers.Binary;

namespace Emulotl.Switch;

public static class RendererData
{
	public static short ReadInt16( ReadOnlySpan<byte> data, int offset ) => BinaryPrimitives.ReadInt16LittleEndian( data[offset..] );

	public static int ReadInt32( ReadOnlySpan<byte> data, int offset ) => BinaryPrimitives.ReadInt32LittleEndian( data[offset..] );

	public static ulong ReadUInt64( ReadOnlySpan<byte> data, int offset ) => BinaryPrimitives.ReadUInt64LittleEndian( data[offset..] );

	public static float ReadSingle( ReadOnlySpan<byte> data, int offset ) => BinaryPrimitives.ReadSingleLittleEndian( data[offset..] );

	public static void ReadSingles( ReadOnlySpan<byte> data, Span<float> target )
	{
		for ( int i = 0; i < target.Length; i++ )
			target[i] = ReadSingle( data, i * sizeof( float ) );
	}

	public static bool IsMapped( GuestMemory memory, ulong address, ulong size )
	{
		if ( address == 0 || size == 0 || address + size < address )
			return false;

		for ( ulong page = address & ~(ulong)GuestMemory.PageMask; page < address + size; page += GuestMemory.PageSize )
		{
			if ( !memory.IsMapped( page ) )
				return false;
		}

		return true;
	}
}
