using System.Buffers.Binary;

namespace Emulotl.Switch;

public sealed class SharedRing( GuestMemory memory )
{
	private const int HeaderSize = 0x40;
	private const int WrittenOffset = 4;
	private const int LostOffset = 8;
	private const int TotalOffset = 12;

	private ulong _address;

	private ulong Header => _address + HeaderSize;
	private ulong Samples => Header + HeaderSize;

	public bool Attach( ulong address, uint capacity )
	{
		_address = address;
		return RendererData.IsMapped( memory, address, HeaderSize * 2 + (ulong)capacity * sizeof( int ) );
	}

	public void Reset()
	{
		memory.Write64( Header, 0 );
		memory.Write32( Header + TotalOffset, 0 );
	}

	public uint ReadPosition() => memory.Read32( Header );

	public uint WritePosition() => memory.Read32( Header + WrittenOffset );

	public void MoveRead( uint count, uint capacity ) => memory.Write32( Header, (ReadPosition() + count) % capacity );

	public void MoveWrite( uint count, uint capacity ) => memory.Write32( Header + WrittenOffset, (WritePosition() + count) % capacity );

	public void CountSamples( uint count, uint capacity )
	{
		uint pending = memory.Read32( Header + TotalOffset ) - memory.Read32( _address + TotalOffset );
		if ( pending >= capacity )
		{
			uint seen = memory.Read32( _address + LostOffset );
			uint lost = memory.Read32( Header + LostOffset ) - seen;
			memory.Write32( Header + LostOffset, lost > lost + count ? seen - 1 : lost + count );
		}

		MoveWrite( count, capacity );
		memory.Write32( Header + TotalOffset, pending + WritePosition() );
	}

	public void Write( uint at, uint capacity, float[] samples )
	{
		if ( at > capacity )
			return;

		Span<byte> data = stackalloc byte[samples.Length * sizeof( int )];
		for ( int i = 0; i < samples.Length; i++ )
			BinaryPrimitives.WriteInt32LittleEndian( data[(i * sizeof( int ))..], (int)samples[i] );
		while ( data.Length > 0 )
		{
			int size = (int)Math.Min( (capacity - at) * sizeof( int ), (uint)data.Length );
			memory.Write( Samples + at * sizeof( int ), data[..size] );
			data = data[size..];
			at = 0;
		}
	}

	public void Read( uint at, uint capacity, float[] samples )
	{
		Span<byte> data = stackalloc byte[samples.Length * sizeof( int )];
		data.Clear();
		for ( Span<byte> rest = data; at <= capacity && rest.Length > 0; at = 0 )
		{
			int size = (int)Math.Min( (capacity - at) * sizeof( int ), (uint)rest.Length );
			memory.Read( Samples + at * sizeof( int ), rest[..size] );
			rest = rest[size..];
		}

		for ( int i = 0; i < samples.Length; i++ )
			samples[i] = BinaryPrimitives.ReadInt32LittleEndian( data[(i * sizeof( int ))..] );
	}
}
