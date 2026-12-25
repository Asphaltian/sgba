using System.Buffers.Binary;

namespace Emulotl.Switch;

public abstract class DriverDevice
{
	public abstract uint Control( uint request, Span<byte> data, ReadOnlySpan<byte> input, Span<byte> output );

	public virtual KernelEvent GetEvent( uint id ) => null;

	public virtual void Close() { }

	protected uint Unsupported( uint request )
	{
		EmuLog.Write( LogCategory.Hardware, LogLevel.Stub, $"{GetType().Name} has no request 0x{request:X8}" );
		return DriverResult.NotImplemented;
	}

	protected static uint Read( ReadOnlySpan<byte> data, int offset ) => BinaryPrimitives.ReadUInt32LittleEndian( data[offset..] );

	protected static ulong ReadLong( ReadOnlySpan<byte> data, int offset ) => BinaryPrimitives.ReadUInt64LittleEndian( data[offset..] );

	protected static void Write( Span<byte> data, int offset, uint value ) => BinaryPrimitives.WriteUInt32LittleEndian( data[offset..], value );

	protected static void WriteLong( Span<byte> data, int offset, ulong value ) => BinaryPrimitives.WriteUInt64LittleEndian( data[offset..], value );
}
