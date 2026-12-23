namespace Emulotl.Nds;

public sealed class CartInterface
{
	private const uint ROMTransfer_ReceiveData = 0;
	private const uint ROMTransfer_SendData = 1;
	private const uint ROMTransfer_End = 2;

	private readonly NDS NDS;
	private readonly NDSCartSlot Parent;
	private readonly uint Num;
	private readonly SysEvent ROMTransferEvent;
	private readonly SysEvent SPITransferEvent;

	public ushort SPICnt { get; private set; }
	private byte SPIData;

	public uint ROMCnt;
	private readonly byte[] ROMCommand = new byte[8];

	private ulong Key2_Seed0;
	private ulong Key2_Seed1;

	private uint ROMTransferPos;
	private uint ROMTransferLen;

	private readonly uint[] ROMData = new uint[2];
	private uint ROMDataPosCPU;
	private uint ROMDataPosCart;
	private uint ROMDataCount;
	private bool ROMDataLate;

	private bool SPISelected;

	private bool Selected => Parent.Cart != null && Parent.CPUSelect == Num;
	private int TransferCycle => (ROMCnt & (1 << 27)) != 0 ? 8 : 5;

	public CartInterface( NDS nds, NDSCartSlot parent, uint num )
	{
		NDS = nds;
		Parent = parent;
		Num = num;
		ROMTransferEvent = num == 0 ? SysEvent.CartRomTransfer9 : SysEvent.CartRomTransfer7;
		SPITransferEvent = num == 0 ? SysEvent.CartSpiTransfer9 : SysEvent.CartSpiTransfer7;
	}

	public void Reset()
	{
		SPICnt = 0;
		SPIData = 0;

		ROMCnt = 0;
		Array.Clear( ROMCommand );

		Key2_Seed0 = 0;
		Key2_Seed1 = 0;

		ROMTransferPos = 0;
		ROMTransferLen = 0;

		Array.Clear( ROMData );
		ROMDataPosCPU = 0;
		ROMDataPosCart = 0;
		ROMDataCount = 0;
		ROMDataLate = false;

		SPISelected = false;
	}

	public void RomEvent( uint funcId )
	{
		switch ( funcId )
		{
			case ROMTransfer_ReceiveData: ROMReceiveData(); break;
			case ROMTransfer_SendData: ROMSendData(); break;
			case ROMTransfer_End: ROMEndTransfer(); break;
		}
	}

	public void WriteROMCommand( uint index, byte val ) => ROMCommand[index] = val;

	public void WriteKey2Seed0( ulong val, ulong mask ) => Key2_Seed0 = (Key2_Seed0 & ~mask) | (val & mask);
	public void WriteKey2Seed1( ulong val, ulong mask ) => Key2_Seed1 = (Key2_Seed1 & ~mask) | (val & mask);

	public void WriteROMCnt( uint val, uint mask )
	{
		val &= mask;
		bool resetrel = (val & ~ROMCnt & (1u << 29)) != 0;
		bool xferstart = (val & ~ROMCnt & (1u << 31)) != 0;
		ROMCnt = (ROMCnt & (~mask | 0x20800000)) | (val & 0xFF7F7FFF);

		if ( resetrel && Parent.CPUSelect == Num )
			Parent.UpdateCartState();

		if ( (val & (1 << 15)) != 0 )
			Parent.ApplyKey2Seeds( Key2_Seed0, Key2_Seed1 );

		if ( (SPICnt & (1 << 15)) == 0 ) return;
		if ( (SPICnt & (1 << 13)) != 0 ) return;
		if ( !xferstart ) return;

		uint datasize = (ROMCnt >> 24) & 0x7;
		if ( datasize == 7 )
			datasize = 4;
		else if ( datasize > 0 )
			datasize = 0x100u << (int)datasize;

		ROMTransferPos = 0;
		ROMTransferLen = datasize;

		if ( Selected )
			Parent.Cart.ROMCommandStart( Parent, ROMCommand );

		ROMDataPosCPU = 0;
		ROMDataPosCart = 0;
		ROMDataCount = 0;
		ROMDataLate = false;

		int xfercycle = TransferCycle;
		int cmddelay = 8 + (int)(ROMCnt & 0x1FFF);
		if ( datasize != 0 )
			cmddelay += (int)((ROMCnt >> 16) & 0x3F);

		if ( (ROMCnt & (1 << 30)) == 0 )
		{
			if ( datasize == 0 )
				NDS.ScheduleEvent( ROMTransferEvent, false, xfercycle * cmddelay, ROMTransfer_End );
			else
				NDS.ScheduleEvent( ROMTransferEvent, false, xfercycle * (cmddelay + 4), ROMTransfer_ReceiveData );
		}
		else
		{
			RaiseDRQ();

			if ( datasize == 0 )
				NDS.ScheduleEvent( ROMTransferEvent, false, xfercycle * cmddelay, ROMTransfer_End );
			else
				NDS.ScheduleEvent( ROMTransferEvent, false, xfercycle * cmddelay, ROMTransfer_SendData );
		}
	}

	private void ROMReceiveData()
	{
		uint data = 0;
		if ( Parent.Cart != null )
			data = Parent.CPUSelect == Num ? Parent.Cart.ROMCommandReceive() : 0xFFFFFFFF;

		ROMData[ROMDataPosCart] = data;
		ROMDataPosCart ^= 1;
		ROMDataCount++;
		ROMTransferPos += 4;

		RaiseDRQ();

		if ( ROMDataCount < 2 )
			ROMAdvanceReceive();
		else
			ROMDataLate = true;
	}

	private void ROMAdvanceReceive()
	{
		if ( ROMTransferPos >= ROMTransferLen )
			return;

		int delay = 4;
		if ( (ROMTransferPos & 0x1FF) == 0 )
			delay += (int)((ROMCnt >> 16) & 0x3F);

		NDS.ScheduleEvent( ROMTransferEvent, false, TransferCycle * delay, ROMTransfer_ReceiveData );
	}

	private void ROMSendData()
	{
		if ( ROMDataCount == 0 )
		{
			ROMDataLate = true;
			return;
		}

		if ( Selected )
			Parent.Cart.ROMCommandTransmit( ROMData[ROMDataPosCart] );

		ROMDataPosCart ^= 1;
		ROMDataCount--;

		ROMTransferPos += 4;
		if ( ROMTransferPos < ROMTransferLen )
			RaiseDRQ();

		ROMAdvanceSend();
	}

	private void ROMAdvanceSend()
	{
		int delay = 4;

		if ( ROMTransferPos < ROMTransferLen )
		{
			if ( (ROMTransferPos & 0x1FF) == 0 )
				delay += (int)((ROMCnt >> 16) & 0x3F);

			NDS.ScheduleEvent( ROMTransferEvent, false, TransferCycle * delay, ROMTransfer_SendData );
		}
		else
		{
			NDS.ScheduleEvent( ROMTransferEvent, false, TransferCycle * delay, ROMTransfer_End );
		}
	}

	private void ROMEndTransfer()
	{
		ROMCnt &= ~(1u << 31);

		ROMTransferPos = 0;
		ROMTransferLen = 0;

		if ( (SPICnt & (1 << 14)) != 0 )
			NDS.SetIRQ( Num, IRQ.CartXferDone );

		if ( Selected )
			Parent.Cart.ROMCommandFinish();
	}

	private void RaiseDRQ()
	{
		ROMCnt |= 1 << 23;
		CheckDMA();
	}

	public void CheckDMA()
	{
		if ( (ROMCnt & (1 << 23)) == 0 )
			return;

		if ( Num != 0 )
			NDS.CheckDMAs( 1, 0x12 );
		else
			NDS.CheckDMAs( 0, 0x05 );
	}

	public uint ReadROMData()
	{
		uint ret = ROMData[ROMDataPosCPU];
		if ( (ROMCnt & (1 << 30)) != 0 )
			return ret;

		ROMDataPosCPU ^= 1;
		if ( ROMDataCount > 0 )
			ROMDataCount--;

		ROMCnt &= ~(1u << 23);

		if ( ROMTransferPos < ROMTransferLen )
		{
			if ( ROMDataLate )
			{
				ROMDataLate = false;
				ROMAdvanceReceive();
			}
		}
		else if ( ROMDataCount == 0 )
		{
			ROMEndTransfer();
		}
		else
		{
			RaiseDRQ();
		}

		return ret;
	}

	public void WriteROMData( uint val, uint mask )
	{
		if ( (ROMCnt & (1 << 30)) == 0 )
			return;

		ROMData[ROMDataPosCPU] = (ROMData[ROMDataPosCPU] & ~mask) | (val & mask);
		if ( (mask & 0xFF000000) == 0 )
			return;

		ROMDataPosCPU ^= 1;
		if ( ROMDataCount < 2 )
			ROMDataCount++;

		ROMCnt &= ~(1u << 23);

		if ( ROMDataLate )
		{
			ROMDataLate = false;
			ROMSendData();
		}
	}

	public void WriteSPICnt( ushort val, ushort mask )
	{
		val &= mask;

		if ( SPISelected && Selected )
		{
			if ( (SPICnt & ~val & (1 << 13)) != 0 )
				Parent.Cart.SPIRelease();
			else if ( (~SPICnt & val & (1 << 13)) != 0 )
				Parent.Cart.SPISelect();
		}

		SPICnt = (ushort)((SPICnt & (~mask | 0x0080)) | (val & 0xE043));
	}

	public byte ReadSPIData()
	{
		if ( (SPICnt & (1 << 15)) == 0 ) return 0;
		if ( (SPICnt & (1 << 13)) == 0 ) return 0;
		if ( (SPICnt & (1 << 7)) != 0 ) return 0;

		return SPIData;
	}

	public void WriteSPIData( byte val )
	{
		if ( (SPICnt & (1 << 15)) == 0 ) return;
		if ( (SPICnt & (1 << 13)) == 0 ) return;
		if ( (SPICnt & (1 << 7)) != 0 ) return;

		SPICnt |= 1 << 7;
		bool hold = (SPICnt & (1 << 6)) != 0;

		if ( Parent.Cart != null )
		{
			if ( Parent.CPUSelect == Num )
			{
				if ( !SPISelected )
					Parent.Cart.SPISelect();

				SPIData = Parent.Cart.SPITransmitReceive( val );

				if ( !hold )
					Parent.Cart.SPIRelease();
			}
			else
			{
				SPIData = 0xFF;
			}
		}
		else
		{
			SPIData = 0;
		}

		SPISelected = hold;

		NDS.ScheduleEvent( SPITransferEvent, false, 8 * (8 << (SPICnt & 0x3)) );
	}

	public void SPITransferDone() => SPICnt = (ushort)(SPICnt & ~(1 << 7));

	public void DoSavestate( Savestate file )
	{
		ushort spiCnt = SPICnt;
		file.Var( ref spiCnt );
		SPICnt = spiCnt;
		file.Var( ref SPIData );

		file.Var( ref ROMCnt );
		file.VarArray( ROMCommand );

		file.Var( ref Key2_Seed0 );
		file.Var( ref Key2_Seed1 );

		file.Var( ref ROMTransferPos );
		file.Var( ref ROMTransferLen );

		file.VarArray( ROMData );
		file.Var( ref ROMDataPosCPU );
		file.Var( ref ROMDataPosCart );
		file.Var( ref ROMDataCount );
		file.Var( ref ROMDataLate );

		file.Var( ref SPISelected );
	}
}
