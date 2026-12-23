using System.Buffers.Binary;
using System.Threading;

namespace Emulotl.Nds;

public sealed class LocalMP
{
	public const int MaxFrameSize = 0x948;
	public const int MaxInstances = 16;

	private const int PacketQueueSize = 0x10000;
	private const int ReplyQueueSize = 0x10000;
	private const int HeaderSize = 24;
	private const uint HeaderMagic = 0x4946494E;
	private const int RecvTimeout = 25;

	private readonly object _queueLock = new();

	private readonly byte[] MPPacketQueue = new byte[PacketQueueSize];
	private readonly byte[] MPReplyQueue = new byte[ReplyQueueSize];
	private readonly uint[] PacketReadOffset = new uint[MaxInstances];
	private readonly uint[] ReplyReadOffset = new uint[MaxInstances];
	private readonly SemaphoreSlim[] SemPool = new SemaphoreSlim[MaxInstances * 2];

	private ushort ConnectedBitmask;
	private uint PacketWriteOffset;
	private uint ReplyWriteOffset;
	private int MPHostinst;
	private int LastHostID = -1;

	public LocalMP()
	{
		for ( int i = 0; i < SemPool.Length; i++ )
			SemPool[i] = new SemaphoreSlim( 0, int.MaxValue );
	}

	public void Begin( int inst )
	{
		lock ( _queueLock )
		{
			PacketReadOffset[inst] = PacketWriteOffset;
			ReplyReadOffset[inst] = ReplyWriteOffset;
			ResetSemaphore( SemPool[inst] );
			ResetSemaphore( SemPool[MaxInstances + inst] );
			ConnectedBitmask |= (ushort)(1 << inst);
		}
	}

	public void End( int inst )
	{
		lock ( _queueLock )
			ConnectedBitmask &= (ushort)~(1 << inst);
	}

	public int SendPacket( int inst, ReadOnlySpan<byte> packet, ulong timestamp ) => SendPacketGeneric( inst, 0, packet, timestamp );
	public int SendCmd( int inst, ReadOnlySpan<byte> packet, ulong timestamp ) => SendPacketGeneric( inst, 1, packet, timestamp );
	public int SendReply( int inst, ReadOnlySpan<byte> packet, ulong timestamp, ushort aid ) => SendPacketGeneric( inst, 2u | ((uint)aid << 16), packet, timestamp );
	public int SendAck( int inst, ReadOnlySpan<byte> packet, ulong timestamp ) => SendPacketGeneric( inst, 3, packet, timestamp );
	public int RecvPacket( int inst, byte[] packet, ref ulong timestamp ) => RecvPacketGeneric( inst, packet, false, ref timestamp );

	public int RecvHostPacket( int inst, byte[] packet, ref ulong timestamp )
	{
		if ( LastHostID != -1 && (ConnectedBitmask & (1 << LastHostID)) == 0 )
			return -1;

		return RecvPacketGeneric( inst, packet, true, ref timestamp );
	}

	public ushort RecvReplies( int inst, byte[] packets, ulong timestamp, ushort aidmask )
	{
		ushort ret = 0;
		ushort myinstmask = (ushort)(1 << inst);
		ushort curinstmask = ConnectedBitmask;

		if ( (myinstmask & curinstmask) == curinstmask )
			return 0;

		Span<byte> header = stackalloc byte[HeaderSize];

		for ( ; ; )
		{
			if ( !SemPool[MaxInstances + inst].Wait( RecvTimeout ) )
				return ret;

			lock ( _queueLock )
			{
				FIFORead( MPReplyQueue, ref ReplyReadOffset[inst], header );

				if ( BinaryPrimitives.ReadUInt32LittleEndian( header ) != HeaderMagic )
				{
					ReplyReadOffset[inst] = ReplyWriteOffset;
					ResetSemaphore( SemPool[MaxInstances + inst] );
					return 0;
				}

				int sender = BinaryPrimitives.ReadInt32LittleEndian( header[4..] );
				uint type = BinaryPrimitives.ReadUInt32LittleEndian( header[8..] );
				int length = BinaryPrimitives.ReadInt32LittleEndian( header[12..] );
				ulong sent = BinaryPrimitives.ReadUInt64LittleEndian( header[16..] );

				if ( sender == inst || sent < timestamp - 32 )
				{
					SkipPacket( ref ReplyReadOffset[inst], length, ReplyQueueSize );
					continue;
				}

				if ( length != 0 )
				{
					int aid = (int)(type >> 16);
					FIFORead( MPReplyQueue, ref ReplyReadOffset[inst], packets.AsSpan( (aid - 1) * 1024, length ) );
					ret |= (ushort)(1 << aid);
				}

				myinstmask |= (ushort)(1 << sender);
				if ( (myinstmask & curinstmask) == curinstmask || (ret & aidmask) == aidmask )
					return ret;
			}
		}
	}

	private int SendPacketGeneric( int inst, uint type, ReadOnlySpan<byte> packet, ulong timestamp )
	{
		if ( packet.Length > MaxFrameSize )
			return 0;

		Span<byte> header = stackalloc byte[HeaderSize];
		BinaryPrimitives.WriteUInt32LittleEndian( header, HeaderMagic );
		BinaryPrimitives.WriteInt32LittleEndian( header[4..], inst );
		BinaryPrimitives.WriteUInt32LittleEndian( header[8..], type );
		BinaryPrimitives.WriteInt32LittleEndian( header[12..], packet.Length );
		BinaryPrimitives.WriteUInt64LittleEndian( header[16..], timestamp );

		type &= 0xFFFF;

		ushort mask;
		int host;

		lock ( _queueLock )
		{
			mask = ConnectedBitmask;

			if ( type == 2 )
			{
				FIFOWrite( MPReplyQueue, ref ReplyWriteOffset, header );
				FIFOWrite( MPReplyQueue, ref ReplyWriteOffset, packet );
			}
			else
			{
				FIFOWrite( MPPacketQueue, ref PacketWriteOffset, header );
				FIFOWrite( MPPacketQueue, ref PacketWriteOffset, packet );
			}

			if ( type == 1 )
			{
				MPHostinst = inst;
				ReplyReadOffset[inst] = ReplyWriteOffset;
				ResetSemaphore( SemPool[MaxInstances + inst] );
			}

			host = MPHostinst;
		}

		if ( type == 2 )
		{
			SemPool[MaxInstances + host].Release();
		}
		else
		{
			for ( int i = 0; i < MaxInstances; i++ )
				if ( (mask & (1 << i)) != 0 )
					SemPool[i].Release();
		}

		return packet.Length;
	}

	private int RecvPacketGeneric( int inst, byte[] packet, bool block, ref ulong timestamp )
	{
		Span<byte> header = stackalloc byte[HeaderSize];

		for ( ; ; )
		{
			if ( !SemPool[inst].Wait( block ? RecvTimeout : 0 ) )
				return 0;

			lock ( _queueLock )
			{
				FIFORead( MPPacketQueue, ref PacketReadOffset[inst], header );

				if ( BinaryPrimitives.ReadUInt32LittleEndian( header ) != HeaderMagic )
				{
					PacketReadOffset[inst] = PacketWriteOffset;
					ResetSemaphore( SemPool[inst] );
					return 0;
				}

				int sender = BinaryPrimitives.ReadInt32LittleEndian( header[4..] );
				uint type = BinaryPrimitives.ReadUInt32LittleEndian( header[8..] );
				int length = BinaryPrimitives.ReadInt32LittleEndian( header[12..] );

				if ( sender == inst )
				{
					SkipPacket( ref PacketReadOffset[inst], length, PacketQueueSize );
					continue;
				}

				if ( length != 0 )
				{
					FIFORead( MPPacketQueue, ref PacketReadOffset[inst], packet.AsSpan( 0, length ) );

					if ( type == 1 )
						LastHostID = sender;
				}

				timestamp = BinaryPrimitives.ReadUInt64LittleEndian( header[16..] );
				return length;
			}
		}
	}

	private static void FIFORead( byte[] queue, ref uint offset, Span<byte> data )
	{
		if ( offset + data.Length >= queue.Length )
		{
			int part1 = queue.Length - (int)offset;
			queue.AsSpan( (int)offset, part1 ).CopyTo( data );
			queue.AsSpan( 0, data.Length - part1 ).CopyTo( data[part1..] );
			offset = (uint)(data.Length - part1);
		}
		else
		{
			queue.AsSpan( (int)offset, data.Length ).CopyTo( data );
			offset += (uint)data.Length;
		}
	}

	private static void FIFOWrite( byte[] queue, ref uint offset, ReadOnlySpan<byte> data )
	{
		if ( offset + data.Length >= queue.Length )
		{
			int part1 = queue.Length - (int)offset;
			data[..part1].CopyTo( queue.AsSpan( (int)offset ) );
			data[part1..].CopyTo( queue );
			offset = (uint)(data.Length - part1);
		}
		else
		{
			data.CopyTo( queue.AsSpan( (int)offset ) );
			offset += (uint)data.Length;
		}
	}

	private static void SkipPacket( ref uint offset, int length, int queueSize )
	{
		offset += (uint)length;
		if ( offset >= queueSize )
			offset -= (uint)queueSize;
	}

	private static void ResetSemaphore( SemaphoreSlim semaphore )
	{
		while ( semaphore.Wait( 0 ) ) { }
	}
}
