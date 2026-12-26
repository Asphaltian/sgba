using System.Buffers.Binary;
using System.IO;

namespace Emulotl.Switch;

public sealed class ProgramMeta
{
	private const uint Magic = 0x4154454D;
	private const int WideAddressSpace = 3;

	public int Priority { get; }
	public int Core { get; }
	public int StackSize { get; }
	public uint SystemResourceSize { get; }
	public ulong ProgramId { get; }
	public bool HasWideAddressSpace { get; }

	public ProgramMeta( byte[] data )
	{
		if ( BinaryPrimitives.ReadUInt32LittleEndian( data ) != Magic )
			throw new InvalidDataException( "The game has no program description" );

		HasWideAddressSpace = (data[0x0C] >> 1 & 7) == WideAddressSpace;
		Priority = data[0x0E];
		Core = data[0x0F];
		SystemResourceSize = BinaryPrimitives.ReadUInt32LittleEndian( data.AsSpan( 0x14 ) );
		StackSize = BinaryPrimitives.ReadInt32LittleEndian( data.AsSpan( 0x1C ) );
		int access = BinaryPrimitives.ReadInt32LittleEndian( data.AsSpan( 0x70 ) );
		ProgramId = BinaryPrimitives.ReadUInt64LittleEndian( data.AsSpan( access + 0x10 ) );
	}
}
