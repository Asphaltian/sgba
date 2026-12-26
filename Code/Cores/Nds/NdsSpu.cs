namespace Emulotl.Nds;

public sealed class SPUChannel
{
	public static readonly sbyte[] ADPCMIndexTable = [-1, -1, -1, -1, 2, 4, 6, 8];

	public static readonly ushort[] ADPCMTable =
	[
		0x0007, 0x0008, 0x0009, 0x000A, 0x000B, 0x000C, 0x000D, 0x000E,
		0x0010, 0x0011, 0x0013, 0x0015, 0x0017, 0x0019, 0x001C, 0x001F,
		0x0022, 0x0025, 0x0029, 0x002D, 0x0032, 0x0037, 0x003C, 0x0042,
		0x0049, 0x0050, 0x0058, 0x0061, 0x006B, 0x0076, 0x0082, 0x008F,
		0x009D, 0x00AD, 0x00BE, 0x00D1, 0x00E6, 0x00FD, 0x0117, 0x0133,
		0x0151, 0x0173, 0x0198, 0x01C1, 0x01EE, 0x0220, 0x0256, 0x0292,
		0x02D4, 0x031C, 0x036C, 0x03C3, 0x0424, 0x048E, 0x0502, 0x0583,
		0x0610, 0x06AB, 0x0756, 0x0812, 0x08E0, 0x09C3, 0x0ABD, 0x0BD0,
		0x0CFF, 0x0E4C, 0x0FBA, 0x114C, 0x1307, 0x14EE, 0x1706, 0x1954,
		0x1BDC, 0x1EA5, 0x21B6, 0x2515, 0x28CA, 0x2CDF, 0x315B, 0x364B,
		0x3BB9, 0x41B2, 0x4844, 0x4F7E, 0x5771, 0x602F, 0x69CE, 0x7462,
		0x7FFF
	];

	public static readonly short[,] PSGTable =
	{
		{ -0x7FFF, -0x7FFF, -0x7FFF, -0x7FFF, -0x7FFF, -0x7FFF, -0x7FFF,  0x7FFF },
		{ -0x7FFF, -0x7FFF, -0x7FFF, -0x7FFF, -0x7FFF, -0x7FFF,  0x7FFF,  0x7FFF },
		{ -0x7FFF, -0x7FFF, -0x7FFF, -0x7FFF, -0x7FFF,  0x7FFF,  0x7FFF,  0x7FFF },
		{ -0x7FFF, -0x7FFF, -0x7FFF, -0x7FFF,  0x7FFF,  0x7FFF,  0x7FFF,  0x7FFF },
		{ -0x7FFF, -0x7FFF, -0x7FFF,  0x7FFF,  0x7FFF,  0x7FFF,  0x7FFF,  0x7FFF },
		{ -0x7FFF, -0x7FFF,  0x7FFF,  0x7FFF,  0x7FFF,  0x7FFF,  0x7FFF,  0x7FFF },
		{ -0x7FFF,  0x7FFF,  0x7FFF,  0x7FFF,  0x7FFF,  0x7FFF,  0x7FFF,  0x7FFF },
		{ -0x7FFF, -0x7FFF, -0x7FFF, -0x7FFF, -0x7FFF, -0x7FFF, -0x7FFF, -0x7FFF }
	};

	private static readonly byte[] VolShift = [4, 3, 2, 0];

	public readonly uint Num;

	public uint Cnt;
	public uint SrcAddr;
	public ushort TimerReload;
	public uint LoopPos;
	public uint Length;

	public byte Volume;
	public byte VolumeShift;
	public byte Pan;

	public bool KeyOn;
	public uint Timer;
	public int Pos;
	public short[] PrevSample = new short[3];
	public short CurSample;
	public ushort NoiseVal;

	public int ADPCMVal;
	public int ADPCMIndex;
	public int ADPCMValLoop;
	public int ADPCMIndexLoop;
	public byte ADPCMCurByte;

	private readonly byte[] FIFO = new byte[32];
	public uint FIFOReadPos;
	public uint FIFOWritePos;
	public uint FIFOReadOffset;
	public uint FIFOLevel;

	private readonly NDS NDS;

	public SPUChannel( uint num, NDS nds )
	{
		Num = num;
		NDS = nds;
	}

	public void Reset()
	{
		KeyOn = false;

		SetCnt( 0 );
		SrcAddr = 0;
		TimerReload = 0;
		LoopPos = 0;
		Length = 0;

		Timer = 0;

		Pos = 0;
		FIFOReadPos = 0;
		FIFOWritePos = 0;
		FIFOReadOffset = 0;
		FIFOLevel = 0;
	}

	public void SetCnt( uint val )
	{
		uint oldcnt = Cnt;
		Cnt = val & 0xFF7F837F;

		Volume = (byte)(Cnt & 0x7F);
		if ( Volume == 127 ) Volume++;

		VolumeShift = VolShift[(Cnt >> 8) & 0x3];

		Pan = (byte)((Cnt >> 16) & 0x7F);
		if ( Pan == 127 ) Pan++;

		if ( (val & (1u << 31)) != 0 && (oldcnt & (1u << 31)) == 0 )
			KeyOn = true;
	}

	public void SetSrcAddr( uint val ) { SrcAddr = val & 0x07FFFFFC; }
	public void SetTimerReload( uint val ) { TimerReload = (ushort)(val & 0xFFFF); }
	public void SetLoopPos( uint val ) { LoopPos = (val & 0xFFFF) << 2; }
	public void SetLength( uint val ) { Length = (val & 0x001FFFFF) << 2; }

	private void FifoWriteU32( uint idx, uint val )
	{
		int b = (int)(idx * 4);
		FIFO[b] = (byte)val;
		FIFO[b + 1] = (byte)(val >> 8);
		FIFO[b + 2] = (byte)(val >> 16);
		FIFO[b + 3] = (byte)(val >> 24);
	}

	private uint FifoReadU32At( uint b )
	{
		return (uint)(FIFO[b] | (FIFO[b + 1] << 8) | (FIFO[b + 2] << 16) | (FIFO[b + 3] << 24));
	}

	private void FifoConsume( uint size )
	{
		FIFOReadPos += size;
		FIFOReadPos &= 0x1F;
		FIFOLevel -= size;

		if ( FIFOLevel <= 16 )
			FIFO_BufferData();
	}

	private sbyte FifoReadS8() { sbyte v = (sbyte)FIFO[FIFOReadPos]; FifoConsume( 1 ); return v; }
	private short FifoReadS16() { short v = (short)(FIFO[FIFOReadPos] | (FIFO[FIFOReadPos + 1] << 8)); FifoConsume( 2 ); return v; }
	private byte FifoReadU8() { byte v = FIFO[FIFOReadPos]; FifoConsume( 1 ); return v; }
	private uint FifoReadU32() { uint v = FifoReadU32At( FIFOReadPos ); FifoConsume( 4 ); return v; }

	public void FIFO_BufferData()
	{
		uint totallen = LoopPos + Length;

		if ( FIFOReadOffset >= totallen )
		{
			uint repeatmode = (Cnt >> 27) & 0x3;
			if ( (repeatmode & 1) != 0 ) FIFOReadOffset = LoopPos;
			else if ( (repeatmode & 2) != 0 ) return;
		}

		uint burstlen = 16;
		if ( (FIFOReadOffset + 16) > totallen )
			burstlen = totallen - FIFOReadOffset;

		if ( (SrcAddr + FIFOReadOffset) >= 0x00004000 )
		{
			for ( uint i = 0; i < burstlen; i += 4 )
			{
				FifoWriteU32( FIFOWritePos, NDS.ARM7Read32( SrcAddr + FIFOReadOffset ) );
				FIFOReadOffset += 4;
				FIFOWritePos++;
				FIFOWritePos &= 0x7;
			}
		}
		else
		{
			for ( uint i = 0; i < burstlen; i += 4 )
			{
				FifoWriteU32( FIFOWritePos, 0 );
				FIFOReadOffset += 4;
				FIFOWritePos++;
				FIFOWritePos &= 0x7;
			}
		}

		FIFOLevel += burstlen;
	}

	public void Start()
	{
		Timer = TimerReload;

		if ( ((Cnt >> 29) & 0x3) == 3 )
			Pos = -1;
		else
			Pos = -3;

		NoiseVal = 0x7FFF;
		PrevSample[0] = 0;
		PrevSample[1] = 0;
		PrevSample[2] = 0;
		CurSample = 0;

		FIFOReadPos = 0;
		FIFOWritePos = 0;
		FIFOReadOffset = 0;
		FIFOLevel = 0;

		if ( ((Cnt >> 29) & 0x3) != 3 )
		{
			FIFO_BufferData();
			FIFO_BufferData();
		}
	}

	public void NextSample_PCM8()
	{
		Pos++;
		if ( Pos < 0 ) return;
		if ( (uint)Pos >= (LoopPos + Length) )
		{
			uint repeat = (Cnt >> 27) & 0x3;
			if ( (repeat & 1) != 0 )
			{
				Pos = (int)LoopPos;
			}
			else if ( (repeat & 2) != 0 )
			{
				CurSample = 0;
				Cnt &= ~(1u << 31);
				return;
			}
		}

		sbyte val = FifoReadS8();
		CurSample = (short)(val << 8);
	}

	public void NextSample_PCM16()
	{
		Pos++;
		if ( Pos < 0 ) return;
		if ( (uint)(Pos << 1) >= (LoopPos + Length) )
		{
			uint repeat = (Cnt >> 27) & 0x3;
			if ( (repeat & 1) != 0 )
			{
				Pos = (int)(LoopPos >> 1);
			}
			else if ( (repeat & 2) != 0 )
			{
				CurSample = 0;
				Cnt &= ~(1u << 31);
				return;
			}
		}

		short val = FifoReadS16();
		CurSample = val;
	}

	public void NextSample_ADPCM()
	{
		Pos++;
		if ( Pos < 8 )
		{
			if ( Pos == 0 )
			{
				uint header = FifoReadU32();
				ADPCMVal = (short)(header & 0xFFFF);
				ADPCMIndex = (int)((header >> 16) & 0x7F);
				if ( ADPCMIndex > 88 ) ADPCMIndex = 88;

				ADPCMValLoop = ADPCMVal;
				ADPCMIndexLoop = ADPCMIndex;
			}

			return;
		}

		if ( (uint)(Pos >> 1) >= (LoopPos + Length) )
		{
			uint repeat = (Cnt >> 27) & 0x3;
			if ( (repeat & 1) != 0 )
			{
				Pos = (int)(LoopPos << 1);
				ADPCMVal = ADPCMValLoop;
				ADPCMIndex = ADPCMIndexLoop;
				ADPCMCurByte = FifoReadU8();
			}
			else if ( (repeat & 2) != 0 )
			{
				CurSample = 0;
				Cnt &= ~(1u << 31);
				return;
			}
		}
		else
		{
			if ( (Pos & 0x1) == 0 )
				ADPCMCurByte = FifoReadU8();
			else
				ADPCMCurByte >>= 4;

			ushort val = ADPCMTable[ADPCMIndex];
			ushort diff = (ushort)(val >> 3);
			if ( (ADPCMCurByte & 0x1) != 0 ) diff += (ushort)(val >> 2);
			if ( (ADPCMCurByte & 0x2) != 0 ) diff += (ushort)(val >> 1);
			if ( (ADPCMCurByte & 0x4) != 0 ) diff += val;

			if ( (ADPCMCurByte & 0x8) != 0 )
			{
				ADPCMVal -= diff;
				if ( ADPCMVal < -0x7FFF ) ADPCMVal = -0x7FFF;
			}
			else
			{
				ADPCMVal += diff;
				if ( ADPCMVal > 0x7FFF ) ADPCMVal = 0x7FFF;
			}

			ADPCMIndex += ADPCMIndexTable[ADPCMCurByte & 0x7];
			if ( ADPCMIndex < 0 ) ADPCMIndex = 0;
			else if ( ADPCMIndex > 88 ) ADPCMIndex = 88;

			if ( Pos == (int)(LoopPos << 1) )
			{
				ADPCMValLoop = ADPCMVal;
				ADPCMIndexLoop = ADPCMIndex;
			}
		}

		CurSample = (short)ADPCMVal;
	}

	public void NextSample_PSG()
	{
		Pos++;
		CurSample = PSGTable[(Cnt >> 24) & 0x7, Pos & 0x7];
	}

	public void NextSample_Noise()
	{
		if ( (NoiseVal & 0x1) != 0 )
		{
			NoiseVal = (ushort)((NoiseVal >> 1) ^ 0x6000);
			CurSample = -0x7FFF;
		}
		else
		{
			NoiseVal >>= 1;
			CurSample = 0x7FFF;
		}
	}

	private int Run( uint cycles, int type )
	{
		if ( (Cnt & (1u << 31)) == 0 ) return 0;

		if ( (type < 3) && ((Length + LoopPos) < 16) ) return 0;

		if ( KeyOn )
		{
			Start();
			KeyOn = false;
		}

		Timer += cycles;

		while ( (Timer >> 16) != 0 )
		{
			Timer = TimerReload + (Timer - 0x10000);

			switch ( type )
			{
				case 0: NextSample_PCM8(); break;
				case 1: NextSample_PCM16(); break;
				case 2: NextSample_ADPCM(); break;
				case 3: NextSample_PSG(); break;
				case 4: NextSample_Noise(); break;
			}

			if ( (Cnt & (1u << 31)) == 0 ) break;
		}

		int val = CurSample;

		val <<= VolumeShift;
		val *= Volume;
		return val;
	}

	public int DoRun( uint cycles )
	{
		switch ( (Cnt >> 29) & 0x3 )
		{
			case 0: return Run( cycles, 0 );
			case 1: return Run( cycles, 1 );
			case 2: return Run( cycles, 2 );
			case 3:
				if ( Num >= 14 )
					return Run( cycles, 4 );
				else if ( Num >= 8 )
					return Run( cycles, 3 );
				return 0;
			default:
				return 0;
		}
	}

	public void PanOutput( int in_, ref int left, ref int right )
	{
		left += (int)(((long)in_ * (128 - Pan)) >> 10);
		right += (int)(((long)in_ * Pan) >> 10);
	}

	public void DoSavestate( Savestate file )
	{
		file.Var( ref Cnt );
		file.Var( ref SrcAddr );
		file.Var( ref TimerReload );
		file.Var( ref LoopPos );
		file.Var( ref Length );

		file.Var( ref Volume );
		file.Var( ref VolumeShift );
		file.Var( ref Pan );

		file.Var( ref KeyOn );
		file.Var( ref Timer );
		file.Var( ref Pos );
		file.VarArray( PrevSample );
		file.Var( ref CurSample );
		file.Var( ref NoiseVal );

		file.Var( ref ADPCMVal );
		file.Var( ref ADPCMIndex );
		file.Var( ref ADPCMValLoop );
		file.Var( ref ADPCMIndexLoop );
		file.Var( ref ADPCMCurByte );

		file.Var( ref FIFOReadPos );
		file.Var( ref FIFOWritePos );
		file.Var( ref FIFOReadOffset );
		file.Var( ref FIFOLevel );
		file.VarArray( FIFO );
	}
}

public sealed class SPUCaptureUnit
{
	public readonly uint Num;

	public byte Cnt;
	public uint DstAddr;
	public ushort TimerReload;
	public uint Length;

	public uint Timer;
	public int Pos;

	private readonly byte[] FIFO = new byte[16];
	public uint FIFOReadPos;
	public uint FIFOWritePos;
	public uint FIFOWriteOffset;
	public uint FIFOLevel;

	private readonly NDS NDS;

	public SPUCaptureUnit( uint num, NDS nds )
	{
		Num = num;
		NDS = nds;
	}

	public void Reset()
	{
		SetCnt( 0 );
		DstAddr = 0;
		TimerReload = 0;
		Length = 0;

		Timer = 0;

		Pos = 0;
		FIFOReadPos = 0;
		FIFOWritePos = 0;
		FIFOWriteOffset = 0;
		FIFOLevel = 0;
	}

	public void SetCnt( byte val )
	{
		if ( (val & 0x80) != 0 && (Cnt & 0x80) == 0 )
			Start();

		val &= 0x8F;
		if ( (val & 0x80) == 0 ) val &= unchecked((byte)~0x01);
		Cnt = val;
	}

	public void SetDstAddr( uint val ) { DstAddr = val & 0x07FFFFFC; }
	public void SetTimerReload( uint val ) { TimerReload = (ushort)(val & 0xFFFF); }
	public void SetLength( uint val ) { Length = val << 2; if ( Length == 0 ) Length = 4; }

	public void Start()
	{
		Timer = TimerReload;
		Pos = 0;
		FIFOReadPos = 0;
		FIFOWritePos = 0;
		FIFOWriteOffset = 0;
		FIFOLevel = 0;
	}

	private uint FifoReadU32At( uint b )
	{
		return (uint)(FIFO[b] | (FIFO[b + 1] << 8) | (FIFO[b + 2] << 16) | (FIFO[b + 3] << 24));
	}

	public void FIFO_FlushData()
	{
		for ( uint i = 0; i < 4; i++ )
		{
			NDS.ARM7Write32( DstAddr + FIFOWriteOffset, FifoReadU32At( FIFOReadPos * 4 ) );

			FIFOReadPos++;
			FIFOReadPos &= 0x3;
			FIFOLevel -= 4;

			FIFOWriteOffset += 4;
			if ( FIFOWriteOffset >= Length )
			{
				FIFOWriteOffset = 0;
				break;
			}
		}
	}

	private void FIFO_WriteS8( sbyte val )
	{
		FIFO[FIFOWritePos] = (byte)val;
		FIFOWritePos += 1;
		FIFOWritePos &= 0xF;
		FIFOLevel += 1;
		if ( FIFOLevel >= 16 ) FIFO_FlushData();
	}

	private void FIFO_WriteS16( short val )
	{
		FIFO[FIFOWritePos] = (byte)val;
		FIFO[(FIFOWritePos + 1) & 0xF] = (byte)(val >> 8);
		FIFOWritePos += 2;
		FIFOWritePos &= 0xF;
		FIFOLevel += 2;
		if ( FIFOLevel >= 16 ) FIFO_FlushData();
	}

	public void Run( uint cycles, int sample )
	{
		Timer += cycles;

		if ( (Cnt & 0x08) != 0 )
		{
			while ( (Timer >> 16) != 0 )
			{
				Timer = TimerReload + (Timer - 0x10000);

				FIFO_WriteS8( (sbyte)(sample >> 8) );
				Pos++;
				if ( Pos >= Length )
				{
					if ( FIFOLevel >= 4 )
						FIFO_FlushData();

					if ( (Cnt & 0x04) != 0 )
					{
						Cnt &= 0x7F;
						return;
					}
					else
						Pos = 0;
				}
			}
		}
		else
		{
			while ( (Timer >> 16) != 0 )
			{
				Timer = TimerReload + (Timer - 0x10000);

				FIFO_WriteS16( (short)sample );
				Pos += 2;
				if ( Pos >= Length )
				{
					if ( FIFOLevel >= 4 )
						FIFO_FlushData();

					if ( (Cnt & 0x04) != 0 )
					{
						Cnt &= 0x7F;
						return;
					}
					else
						Pos = 0;
				}
			}
		}
	}

	public void DoSavestate( Savestate file )
	{
		file.Var( ref Cnt );
		file.Var( ref DstAddr );
		file.Var( ref TimerReload );
		file.Var( ref Length );

		file.Var( ref Timer );
		file.Var( ref Pos );

		file.Var( ref FIFOReadPos );
		file.Var( ref FIFOWritePos );
		file.Var( ref FIFOWriteOffset );
		file.Var( ref FIFOLevel );
		file.VarArray( FIFO );
	}
}

public sealed class SPU
{
	private uint Cnt;
	private byte MasterVolume;
	private ushort Bias;
	private bool Mute;

	private uint MixInterval = 1024;

	private readonly short[] OutputLastSamples = new short[2];

	private readonly SPUChannel[] Channels = new SPUChannel[16];
	private readonly SPUCaptureUnit[] Capture = new SPUCaptureUnit[2];

	private readonly NDS NDS;
	private readonly NdsAudio Output;

	public SPU( NDS nds, NdsAudio output )
	{
		NDS = nds;
		Output = output;

		for ( uint i = 0; i < 16; i++ )
			Channels[i] = new SPUChannel( i, nds );

		Capture[0] = new SPUCaptureUnit( 0, nds );
		Capture[1] = new SPUCaptureUnit( 1, nds );
	}

	public void Reset()
	{
		Cnt = 0;
		MasterVolume = 0;
		Bias = 0;
		Mute = true;

		for ( int i = 0; i < 16; i++ )
			Channels[i].Reset();

		Capture[0].Reset();
		Capture[1].Reset();

		NDS.ScheduleEvent( SysEvent.Spu, false, 1024 );
	}

	public void SetPowerCnt( uint val )
	{
		Mute = (val & (1 << 0)) == 0;
	}

	public void SetBias( ushort bias ) { Bias = bias; }

	public void Mix( uint spucycles )
	{
		int left = 0, right = 0;
		int leftoutput = 0, rightoutput = 0;

		if ( (Cnt & (1 << 15)) != 0 )
		{
			int ch0 = Channels[0].DoRun( spucycles );
			int ch1 = Channels[1].DoRun( spucycles );
			int ch2 = Channels[2].DoRun( spucycles );
			int ch3 = Channels[3].DoRun( spucycles );

			Channels[0].PanOutput( ch0, ref left, ref right );
			Channels[2].PanOutput( ch2, ref left, ref right );

			if ( (Cnt & (1 << 12)) == 0 ) Channels[1].PanOutput( ch1, ref left, ref right );
			if ( (Cnt & (1 << 13)) == 0 ) Channels[3].PanOutput( ch3, ref left, ref right );

			for ( int i = 4; i < 16; i++ )
			{
				SPUChannel chan = Channels[i];
				int channel = chan.DoRun( spucycles );
				chan.PanOutput( channel, ref left, ref right );
			}

			if ( (Capture[0].Cnt & (1 << 7)) != 0 )
			{
				int val = left;
				val >>= 8;
				if ( val < -0x8000 ) val = -0x8000;
				else if ( val > 0x7FFF ) val = 0x7FFF;
				Capture[0].Run( spucycles, val );
			}

			if ( (Capture[1].Cnt & (1 << 7)) != 0 )
			{
				int val = right;
				val >>= 8;
				if ( val < -0x8000 ) val = -0x8000;
				else if ( val > 0x7FFF ) val = 0x7FFF;
				Capture[1].Run( spucycles, val );
			}

			switch ( Cnt & 0x0300 )
			{
				case 0x0000:
					leftoutput = left;
					break;
				case 0x0100:
					{
						int pan = 128 - Channels[1].Pan;
						leftoutput = (int)(((long)ch1 * pan) >> 10);
						break;
					}
				case 0x0200:
					{
						int pan = 128 - Channels[3].Pan;
						leftoutput = (int)(((long)ch3 * pan) >> 10);
						break;
					}
				case 0x0300:
					{
						int pan1 = 128 - Channels[1].Pan;
						int pan3 = 128 - Channels[3].Pan;
						leftoutput = (int)((((long)ch1 * pan1) >> 10) + (((long)ch3 * pan3) >> 10));
						break;
					}
			}

			switch ( Cnt & 0x0C00 )
			{
				case 0x0000:
					rightoutput = right;
					break;
				case 0x0400:
					{
						int pan = Channels[1].Pan;
						rightoutput = (int)(((long)ch1 * pan) >> 10);
						break;
					}
				case 0x0800:
					{
						int pan = Channels[3].Pan;
						rightoutput = (int)(((long)ch3 * pan) >> 10);
						break;
					}
				case 0x0C00:
					{
						int pan1 = Channels[1].Pan;
						int pan3 = Channels[3].Pan;
						rightoutput = (int)((((long)ch1 * pan1) >> 10) + (((long)ch3 * pan3) >> 10));
						break;
					}
			}
		}

		leftoutput = (int)(((long)leftoutput * MasterVolume) >> 7);
		rightoutput = (int)(((long)rightoutput * MasterVolume) >> 7);

		leftoutput >>= 8;
		rightoutput >>= 8;

		leftoutput += (Bias << 6) - 0x8000;
		rightoutput += (Bias << 6) - 0x8000;

		short outL, outR;
		if ( Mute )
		{
			outL = 0;
			outR = 0;
		}
		else
		{
			outL = (short)Math.Clamp( leftoutput, -0x8000, 0x7FFF );
			outR = (short)Math.Clamp( rightoutput, -0x8000, 0x7FFF );
		}

		OutputLastSamples[0] = outL;
		OutputLastSamples[1] = outR;

		Output.PushSample( outL, outR );

		NDS.Mic.Advance( spucycles << 1 );

		NDS.ScheduleEvent( SysEvent.Spu, true, (int)MixInterval, 0, MixInterval >> 1 );
	}

	public byte Read8( uint addr )
	{
		if ( addr < 0x04000500 )
		{
			SPUChannel chan = Channels[(addr >> 4) & 0xF];

			switch ( addr & 0xF )
			{
				case 0x0: return (byte)(chan.Cnt & 0xFF);
				case 0x1: return (byte)((chan.Cnt >> 8) & 0xFF);
				case 0x2: return (byte)((chan.Cnt >> 16) & 0xFF);
				case 0x3: return (byte)(chan.Cnt >> 24);
			}
		}
		else
		{
			switch ( addr )
			{
				case 0x04000500: return (byte)(Cnt & 0x7F);
				case 0x04000501: return (byte)(Cnt >> 8);

				case 0x04000508: return Capture[0].Cnt;
				case 0x04000509: return Capture[1].Cnt;
			}
		}

		return 0;
	}

	public ushort Read16( uint addr )
	{
		if ( addr < 0x04000500 )
		{
			SPUChannel chan = Channels[(addr >> 4) & 0xF];

			switch ( addr & 0xF )
			{
				case 0x0: return (ushort)(chan.Cnt & 0xFFFF);
				case 0x2: return (ushort)(chan.Cnt >> 16);
			}
		}
		else
		{
			switch ( addr )
			{
				case 0x04000500: return (ushort)Cnt;
				case 0x04000504: return Bias;

				case 0x04000508: return (ushort)(Capture[0].Cnt | (Capture[1].Cnt << 8));
			}
		}

		return 0;
	}

	public uint Read32( uint addr )
	{
		if ( addr < 0x04000500 )
		{
			SPUChannel chan = Channels[(addr >> 4) & 0xF];

			switch ( addr & 0xF )
			{
				case 0x0: return chan.Cnt;
			}
		}
		else
		{
			switch ( addr )
			{
				case 0x04000500: return Cnt;
				case 0x04000504: return Bias;

				case 0x04000508: return (uint)(Capture[0].Cnt | (Capture[1].Cnt << 8));

				case 0x04000510: return Capture[0].DstAddr;
				case 0x04000518: return Capture[1].DstAddr;
			}
		}

		return 0;
	}

	public void Write8( uint addr, byte val )
	{
		if ( addr < 0x04000500 )
		{
			SPUChannel chan = Channels[(addr >> 4) & 0xF];

			switch ( addr & 0xF )
			{
				case 0x0: chan.SetCnt( (chan.Cnt & 0xFFFFFF00) | val ); return;
				case 0x1: chan.SetCnt( (chan.Cnt & 0xFFFF00FF) | ((uint)val << 8) ); return;
				case 0x2: chan.SetCnt( (chan.Cnt & 0xFF00FFFF) | ((uint)val << 16) ); return;
				case 0x3: chan.SetCnt( (chan.Cnt & 0x00FFFFFF) | ((uint)val << 24) ); return;
			}
		}
		else
		{
			switch ( addr )
			{
				case 0x04000500:
					Cnt = (Cnt & 0xBF00) | (uint)(val & 0x7F);
					MasterVolume = (byte)(Cnt & 0x7F);
					if ( MasterVolume == 127 ) MasterVolume++;
					return;
				case 0x04000501:
					Cnt = (Cnt & 0x007F) | (uint)((val & 0xBF) << 8);
					return;

				case 0x04000508:
					Capture[0].SetCnt( val );
					return;
				case 0x04000509:
					Capture[1].SetCnt( val );
					return;
			}
		}
	}

	public void Write16( uint addr, ushort val )
	{
		if ( addr < 0x04000500 )
		{
			SPUChannel chan = Channels[(addr >> 4) & 0xF];

			switch ( addr & 0xF )
			{
				case 0x0: chan.SetCnt( (chan.Cnt & 0xFFFF0000) | val ); return;
				case 0x2: chan.SetCnt( (chan.Cnt & 0x0000FFFF) | ((uint)val << 16) ); return;
				case 0x8:
					chan.SetTimerReload( val );
					if ( (addr & 0xF0) == 0x10 ) Capture[0].SetTimerReload( val );
					else if ( (addr & 0xF0) == 0x30 ) Capture[1].SetTimerReload( val );
					return;
				case 0xA: chan.SetLoopPos( val ); return;

				case 0xC: chan.SetLength( ((chan.Length >> 2) & 0xFFFF0000) | val ); return;
				case 0xE: chan.SetLength( ((chan.Length >> 2) & 0x0000FFFF) | ((uint)val << 16) ); return;
			}
		}
		else
		{
			switch ( addr )
			{
				case 0x04000500:
					Cnt = (uint)(val & 0xBF7F);
					MasterVolume = (byte)(Cnt & 0x7F);
					if ( MasterVolume == 127 ) MasterVolume++;
					return;

				case 0x04000504:
					Bias = (ushort)(val & 0x3FF);
					return;

				case 0x04000508:
					Capture[0].SetCnt( (byte)(val & 0xFF) );
					Capture[1].SetCnt( (byte)(val >> 8) );
					return;

				case 0x04000514: Capture[0].SetLength( val ); return;
				case 0x0400051C: Capture[1].SetLength( val ); return;
			}
		}
	}

	public void Write32( uint addr, uint val )
	{
		if ( addr < 0x04000500 )
		{
			SPUChannel chan = Channels[(addr >> 4) & 0xF];

			switch ( addr & 0xF )
			{
				case 0x0: chan.SetCnt( val ); return;
				case 0x4: chan.SetSrcAddr( val ); return;
				case 0x8:
					chan.SetLoopPos( val >> 16 );
					val &= 0xFFFF;
					chan.SetTimerReload( val );
					if ( (addr & 0xF0) == 0x10 ) Capture[0].SetTimerReload( val );
					else if ( (addr & 0xF0) == 0x30 ) Capture[1].SetTimerReload( val );
					return;
				case 0xC: chan.SetLength( val ); return;
			}
		}
		else
		{
			switch ( addr )
			{
				case 0x04000500:
					Cnt = val & 0xBF7F;
					MasterVolume = (byte)(Cnt & 0x7F);
					if ( MasterVolume == 127 ) MasterVolume++;
					return;

				case 0x04000504:
					Bias = (ushort)(val & 0x3FF);
					return;

				case 0x04000508:
					Capture[0].SetCnt( (byte)(val & 0xFF) );
					Capture[1].SetCnt( (byte)(val >> 8) );
					return;

				case 0x04000510: Capture[0].SetDstAddr( val ); return;
				case 0x04000514: Capture[0].SetLength( val & 0xFFFF ); return;
				case 0x04000518: Capture[1].SetDstAddr( val ); return;
				case 0x0400051C: Capture[1].SetLength( val & 0xFFFF ); return;
			}
		}
	}

	public void DoSavestate( Savestate file )
	{
		file.Section( "SPU." );

		file.Var( ref Cnt );
		file.Var( ref MasterVolume );
		file.Var( ref Bias );

		file.VarArray( OutputLastSamples );
		file.Var( ref MixInterval );
		file.Var( ref Mute );

		foreach ( SPUChannel channel in Channels )
			channel.DoSavestate( file );

		foreach ( SPUCaptureUnit capture in Capture )
			capture.DoSavestate( file );
	}
}
