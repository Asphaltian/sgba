using System.Buffers.Binary;

namespace Emulotl.Nds;

public sealed class WifiAP
{
	private const byte APChannel = 6;

	private static readonly byte[] APName = "melonAP"u8.ToArray();
	private static readonly byte[] APMac = { 0x00, 0xF0, 0x77, 0x77, 0x77, 0x77 };
	private static readonly byte[] BroadcastMac = { 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF };
	private static readonly byte[] Rates = { 0x01, 0x02, 0x82, 0x84 };

	private readonly byte[] PacketBuffer = new byte[2048];

	private ulong USCounter;
	private ushort SeqNo;
	private bool BeaconDue;
	private int PacketLen;
	private int RXNum;
	private int ClientStatus;

	public void Reset()
	{
		USCounter = 0x428888000UL;
		SeqNo = 0x0120;

		BeaconDue = false;

		Array.Clear( PacketBuffer );
		PacketLen = 0;
		RXNum = 0;

		ClientStatus = 0;
	}

	public void MSTimer()
	{
		USCounter += 0x400;

		if ( ((uint)USCounter & 0x1FC00) == 0 )
			BeaconDue = true;
	}

	public int SendPacket( ReadOnlySpan<byte> data )
	{
		if ( data[9] != APChannel )
			return 0;

		int len = data.Length;
		data = data[12..];

		ushort framectl = BinaryPrimitives.ReadUInt16LittleEndian( data );
		return ((framectl >> 2) & 0x3) == 0 ? HandleManagementFrame( data, framectl, len ) : 0;
	}

	public int RecvPacket( byte[] data )
	{
		if ( BeaconDue )
		{
			BeaconDue = false;

			int p = WriteHeader( data, 12, 0x0080, BroadcastMac );
			p = WriteBeaconInfo( data, p );
			data[p++] = 0x05;
			data[p++] = 0x04;
			for ( int i = 0; i < 4; i++ )
				data[p++] = 0;
			p = WriteName( data, p );

			return FinishPacket( data, p );
		}

		if ( RXNum != 0 )
		{
			RXNum = 0;
			Array.Copy( PacketBuffer, 0, data, 12, PacketLen );
			return FinishPacket( data, 12 + PacketLen );
		}

		return 0;
	}

	private int HandleManagementFrame( ReadOnlySpan<byte> data, ushort framectl, int len )
	{
		if ( RXNum != 0 )
			return 0;

		int subtype = (framectl >> 4) & 0xF;
		if ( subtype != 0x4 && !data.Slice( 16, 6 ).SequenceEqual( APMac ) )
			return 0;

		ReadOnlySpan<byte> client = data.Slice( 10, 6 );
		int p;

		switch ( subtype )
		{
			case 0x0:
				if ( ClientStatus != 1 )
					return 0;

				ClientStatus = 2;

				p = WriteHeader( PacketBuffer, 0, 0x0010, client );
				p = Write16( PacketBuffer, p, 0x0021 );
				p = Write16( PacketBuffer, p, 0 );
				p = Write16( PacketBuffer, p, 0xC001 );
				p = WriteBytes( PacketBuffer, p, Rates );
				break;

			case 0x4:
				p = WriteHeader( PacketBuffer, 0, 0x0050, client );
				p = WriteBeaconInfo( PacketBuffer, p );
				p = WriteName( PacketBuffer, p );
				break;

			case 0xA:
				ClientStatus = 1;

				p = WriteHeader( PacketBuffer, 0, 0x00A0, client );
				p = Write16( PacketBuffer, p, 3 );
				break;

			case 0xB:
				ClientStatus = 1;

				p = WriteHeader( PacketBuffer, 0, 0x00B0, client );
				p = Write16( PacketBuffer, p, 0 );
				p = Write16( PacketBuffer, p, 2 );
				p = Write16( PacketBuffer, p, 0 );
				break;

			case 0xC:
				ClientStatus = 0;

				p = WriteHeader( PacketBuffer, 0, 0x00C0, client );
				p = Write16( PacketBuffer, p, 3 );
				break;

			default:
				return 0;
		}

		PacketLen = p;
		RXNum = 1;
		return len;
	}

	private int WriteHeader( byte[] buffer, int p, ushort framectl, ReadOnlySpan<byte> receiver )
	{
		p = Write16( buffer, p, framectl );
		p = Write16( buffer, p, 0 );
		p = WriteBytes( buffer, p, receiver );
		p = WriteBytes( buffer, p, APMac );
		p = WriteBytes( buffer, p, APMac );
		p = Write16( buffer, p, SeqNo );
		SeqNo += 0x10;
		return p;
	}

	private int WriteBeaconInfo( byte[] buffer, int p )
	{
		BinaryPrimitives.WriteUInt64LittleEndian( buffer.AsSpan( p ), USCounter );
		p = Write16( buffer, p + 8, 128 );
		p = Write16( buffer, p, 0x0021 );
		p = WriteBytes( buffer, p, Rates );
		buffer[p++] = 0x03;
		buffer[p++] = 0x01;
		buffer[p++] = APChannel;
		return p;
	}

	private static int WriteName( byte[] buffer, int p )
	{
		buffer[p++] = 0x00;
		buffer[p++] = (byte)APName.Length;
		return WriteBytes( buffer, p, APName );
	}

	private static int FinishPacket( byte[] data, int p )
	{
		while ( ((p - 12) & 0x3) != 0 )
			data[p++] = 0xFF;

		BinaryPrimitives.WriteUInt32LittleEndian( data.AsSpan( p ), 0xDEADBEEF );
		p += 4;

		int len = p - 12;
		Array.Clear( data, 0, 8 );
		data[8] = 20;
		data[9] = APChannel;
		Write16( data, 10, (ushort)len );

		return len + 12;
	}

	private static int Write16( byte[] buffer, int p, ushort value )
	{
		BinaryPrimitives.WriteUInt16LittleEndian( buffer.AsSpan( p ), value );
		return p + 2;
	}

	private static int WriteBytes( byte[] buffer, int p, ReadOnlySpan<byte> value )
	{
		value.CopyTo( buffer.AsSpan( p ) );
		return p + value.Length;
	}
}
