using System.Buffers.Binary;

namespace Emulotl.Switch;

public sealed class GraphicBuffer
{
	private const int HeaderSize = 0x28;
	private const int SurfaceOffset = HeaderSize + 0x34;

	private readonly byte[] _data;

	public GraphicBuffer( ReadOnlySpan<byte> data )
	{
		_data = data.ToArray();
	}

	public ReadOnlySpan<byte> Data => _data;
	public int Width => Read( 0x04 );
	public int Height => Read( 0x08 );
	public int Format => Read( 0x10 );
	public uint MapId => (uint)Read( HeaderSize + 0x04 );
	public bool IsBlockLinear => Read( SurfaceOffset + 0x10 ) == 3;
	public int Pitch => Read( SurfaceOffset + 0x14 );
	public uint Offset => (uint)Read( SurfaceOffset + 0x1C );
	public int BlockHeightShift => Read( SurfaceOffset + 0x24 );

	private int Read( int offset ) => BinaryPrimitives.ReadInt32LittleEndian( _data.AsSpan( offset ) );
}
