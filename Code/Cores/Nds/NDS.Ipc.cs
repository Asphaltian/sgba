namespace Emulotl.Nds;

public sealed partial class NDS
{
	public ushort IPCSync9, IPCSync7;
	public ushort IPCFIFOCnt9, IPCFIFOCnt7;
	public FIFO<uint> IPCFIFO9 = new( 16 );
	public FIFO<uint> IPCFIFO7 = new( 16 );

	private void ResetIpc()
	{
		IPCSync9 = 0;
		IPCSync7 = 0;
		IPCFIFOCnt9 = 0;
		IPCFIFOCnt7 = 0;
		IPCFIFO9.Clear();
		IPCFIFO7.Clear();
	}

	private void WriteIPCSync9( ushort val )
	{
		IPCSync7 = (ushort)((IPCSync7 & 0xFFF0) | ((val & 0x0F00) >> 8));
		IPCSync9 = (ushort)((IPCSync9 & 0xB0FF) | (val & 0x4F00));

		if ( (val & 0x2000) != 0 && (IPCSync7 & 0x4000) != 0 )
			SetIRQ( 1, IRQ.IPCSync );
	}

	private void WriteIPCSync7( ushort val )
	{
		IPCSync9 = (ushort)((IPCSync9 & 0xFFF0) | ((val & 0x0F00) >> 8));
		IPCSync7 = (ushort)((IPCSync7 & 0xB0FF) | (val & 0x4F00));

		if ( (val & 0x2000) != 0 && (IPCSync9 & 0x4000) != 0 )
			SetIRQ( 0, IRQ.IPCSync );
	}

	private static ushort IPCFIFOStatus( ushort cnt, FIFO<uint> send, FIFO<uint> recv )
	{
		if ( send.IsEmpty() ) cnt |= 0x0001;
		else if ( send.IsFull() ) cnt |= 0x0002;
		if ( recv.IsEmpty() ) cnt |= 0x0100;
		else if ( recv.IsFull() ) cnt |= 0x0200;
		return cnt;
	}

	private void WriteIPCFIFOCnt( uint cpu, ref ushort cnt, FIFO<uint> send, FIFO<uint> recv, ushort val )
	{
		if ( (val & 0x0008) != 0 )
			send.Clear();
		if ( (val & 0x0004) != 0 && (cnt & 0x0004) == 0 && send.IsEmpty() )
			SetIRQ( cpu, IRQ.IPCSendDone );
		if ( (val & 0x0400) != 0 && (cnt & 0x0400) == 0 && !recv.IsEmpty() )
			SetIRQ( cpu, IRQ.IPCRecv );
		if ( (val & 0x4000) != 0 )
			cnt &= 0xBFFF;
		cnt = (ushort)((val & 0x8404) | (cnt & 0x4000));
	}

	private void IPCFIFOSend( uint cpu, uint val )
	{
		ref ushort cnt = ref cpu == 0 ? ref IPCFIFOCnt9 : ref IPCFIFOCnt7;
		if ( (cnt & 0x8000) == 0 )
			return;

		FIFO<uint> fifo = cpu == 0 ? IPCFIFO9 : IPCFIFO7;
		if ( fifo.IsFull() )
		{
			cnt |= 0x4000;
			return;
		}

		bool wasempty = fifo.IsEmpty();
		fifo.Write( val );

		int remotecnt = cpu == 0 ? IPCFIFOCnt7 : IPCFIFOCnt9;
		if ( (remotecnt & 0x0400) != 0 && wasempty )
			SetIRQ( cpu ^ 1, IRQ.IPCRecv );
	}

	private uint IPCFIFOReceive( uint cpu )
	{
		ref ushort cnt = ref cpu == 0 ? ref IPCFIFOCnt9 : ref IPCFIFOCnt7;
		FIFO<uint> fifo = cpu == 0 ? IPCFIFO7 : IPCFIFO9;

		if ( (cnt & 0x8000) == 0 )
			return fifo.Peek();

		if ( fifo.IsEmpty() )
		{
			cnt |= 0x4000;
			return fifo.Peek();
		}

		uint ret = fifo.Read();

		int remotecnt = cpu == 0 ? IPCFIFOCnt7 : IPCFIFOCnt9;
		if ( fifo.IsEmpty() && (remotecnt & 0x0004) != 0 )
			SetIRQ( cpu ^ 1, IRQ.IPCSendDone );

		return ret;
	}
}
