namespace Emulotl.Gba;

public partial class GbaBios
{
	public Gba Gba { get; }

	public bool HleActive;

	public int BiosStall;

	public GbaBios( Gba gba )
	{
		Gba = gba;
	}

	public bool HandleSwi( uint comment )
	{
		switch ( comment )
		{
			case 0xF0:
				Gba.Cpu.Registers[11] = (uint)BiosStall;
				return true;
			case 0xFA:
				Gba.Memory.FlushAgbPrint();
				return true;
			case (uint)GbaSwi.BugJumpToEwram:
				Gba.Cpu.JumpToEwramSwi();
				return true;
		}

		HleActive = true;
		BiosStall = 0;
		bool useStall = false;

		switch ( (GbaSwi)comment )
		{
			case GbaSwi.SoftReset:
				Gba.Cpu.RaiseSwi();
				break;
			case GbaSwi.RegisterRamReset: RegisterRamReset(); break;
			case GbaSwi.Halt:
				HleActive = false;
				return false;
			case GbaSwi.Stop: break;
			case GbaSwi.IntrWait:
			case GbaSwi.VBlankIntrWait:
				HleActive = false;
				return false;
			case GbaSwi.Div:
				useStall = true;
				Div();
				break;
			case GbaSwi.DivArm:
				useStall = true;
				DivArm();
				break;
			case GbaSwi.Sqrt:
				useStall = true;
				Sqrt();
				break;
			case GbaSwi.ArcTan:
				useStall = true;
				ArcTan();
				break;
			case GbaSwi.ArcTan2:
				useStall = true;
				ArcTan2();
				break;
			case GbaSwi.CpuSet:
			case GbaSwi.CpuFastSet:
				if ( (int)Gba.Cpu.Registers[0] >> 24 < 2 )
				{
					EmuLog.Write( LogCategory.Bios, LogLevel.GameError, "Cannot CpuSet from BIOS" );
					break;
				}

				uint alignmentMask = (Gba.Cpu.Registers[2] & (1u << 26)) != 0 ? 3u : 1u;
				if ( (Gba.Cpu.Registers[0] & alignmentMask) != 0 )
					EmuLog.Write( LogCategory.Bios, LogLevel.GameError, "Misaligned CpuSet source" );
				if ( (Gba.Cpu.Registers[1] & alignmentMask) != 0 )
					EmuLog.Write( LogCategory.Bios, LogLevel.GameError, "Misaligned CpuSet destination" );

				HleActive = false;
				return false;
			case GbaSwi.GetBiosChecksum: GetBiosChecksum(); break;
			case GbaSwi.BgAffineSet: BgAffineSet(); break;
			case GbaSwi.ObjAffineSet: ObjAffineSet(); break;
			case GbaSwi.BitUnPack:
				if ( (int)Gba.Cpu.Registers[0] < 0x02000000 )
				{
					EmuLog.Write( LogCategory.Bios, LogLevel.GameError, "Bad BitUnPack source" );
					break;
				}

				switch ( Gba.Cpu.Registers[1] >> 24 )
				{
					default:
						EmuLog.Write( LogCategory.Bios, LogLevel.GameError, "Bad BitUnPack destination" );
						goto case 0x2;
					case 0x2:
					case 0x3:
					case 0x6:
						BitUnPack();
						break;
				}
				break;
			case GbaSwi.LZ77UncompWram:
				if ( (Gba.Cpu.Registers[0] & 0x0E000000) == 0 )
				{
					EmuLog.Write( LogCategory.Bios, LogLevel.GameError, "Bad LZ77 source" );
					break;
				}

				switch ( Gba.Cpu.Registers[1] >> 24 )
				{
					default:
						EmuLog.Write( LogCategory.Bios, LogLevel.GameError, "Bad LZ77 destination" );
						goto case 0x2;
					case 0x2:
					case 0x3:
					case 0x6:
						useStall = true;
						LZ77UnCompWram();
						break;
				}
				break;
			case GbaSwi.LZ77UncompVram:
				if ( (Gba.Cpu.Registers[0] & 0x0E000000) == 0 )
				{
					EmuLog.Write( LogCategory.Bios, LogLevel.GameError, "Bad LZ77 source" );
					break;
				}

				switch ( Gba.Cpu.Registers[1] >> 24 )
				{
					default:
						EmuLog.Write( LogCategory.Bios, LogLevel.GameError, "Bad LZ77 destination" );
						goto case 0x2;
					case 0x2:
					case 0x3:
					case 0x6:
						useStall = true;
						LZ77UnCompVram();
						break;
				}
				break;
			case GbaSwi.HuffmanUncomp:
				if ( (Gba.Cpu.Registers[0] & 0x0E000000) == 0 )
				{
					EmuLog.Write( LogCategory.Bios, LogLevel.GameError, "Bad Huffman source" );
					break;
				}

				switch ( Gba.Cpu.Registers[1] >> 24 )
				{
					default:
						EmuLog.Write( LogCategory.Bios, LogLevel.GameError, "Bad Huffman destination" );
						goto case 0x2;
					case 0x2:
					case 0x3:
					case 0x6:
						HuffmanUnComp();
						break;
				}
				break;
			case GbaSwi.RLUncompWram:
				if ( (Gba.Cpu.Registers[0] & 0x0E000000) == 0 )
				{
					EmuLog.Write( LogCategory.Bios, LogLevel.GameError, "Bad RL source" );
					break;
				}

				switch ( Gba.Cpu.Registers[1] >> 24 )
				{
					default:
						EmuLog.Write( LogCategory.Bios, LogLevel.GameError, "Bad RL destination" );
						goto case 0x2;
					case 0x2:
					case 0x3:
					case 0x6:
						RLUnCompWram();
						break;
				}
				break;
			case GbaSwi.RLUncompVram:
				if ( (Gba.Cpu.Registers[0] & 0x0E000000) == 0 )
				{
					EmuLog.Write( LogCategory.Bios, LogLevel.GameError, "Bad RL source" );
					break;
				}

				switch ( Gba.Cpu.Registers[1] >> 24 )
				{
					default:
						EmuLog.Write( LogCategory.Bios, LogLevel.GameError, "Bad RL destination" );
						goto case 0x2;
					case 0x2:
					case 0x3:
					case 0x6:
						RLUnCompVram();
						break;
				}
				break;
			case GbaSwi.Diff8BitUnfilterWram:
				if ( (Gba.Cpu.Registers[0] & 0x0E000000) == 0 )
				{
					EmuLog.Write( LogCategory.Bios, LogLevel.GameError, "Bad UnFilter source" );
					break;
				}

				switch ( Gba.Cpu.Registers[1] >> 24 )
				{
					default:
						EmuLog.Write( LogCategory.Bios, LogLevel.GameError, "Bad UnFilter destination" );
						goto case 0x2;
					case 0x2:
					case 0x3:
					case 0x6:
						Diff8BitUnFilterWram();
						break;
				}
				break;
			case GbaSwi.Diff8BitUnfilterVram:
				if ( (Gba.Cpu.Registers[0] & 0x0E000000) == 0 )
				{
					EmuLog.Write( LogCategory.Bios, LogLevel.GameError, "Bad UnFilter source" );
					break;
				}

				switch ( Gba.Cpu.Registers[1] >> 24 )
				{
					default:
						EmuLog.Write( LogCategory.Bios, LogLevel.GameError, "Bad UnFilter destination" );
						goto case 0x2;
					case 0x2:
					case 0x3:
					case 0x6:
						Diff8BitUnFilterVram();
						break;
				}
				break;
			case GbaSwi.Diff16BitUnfilter:
				if ( (Gba.Cpu.Registers[0] & 0x0E000000) == 0 )
				{
					EmuLog.Write( LogCategory.Bios, LogLevel.GameError, "Bad UnFilter source" );
					break;
				}

				switch ( Gba.Cpu.Registers[1] >> 24 )
				{
					default:
						EmuLog.Write( LogCategory.Bios, LogLevel.GameError, "Bad UnFilter destination" );
						goto case 0x2;
					case 0x2:
					case 0x3:
					case 0x6:
						Diff16BitUnFilter();
						break;
				}
				break;
			case GbaSwi.SoundBias:
				EmuLog.Write( LogCategory.Bios, LogLevel.Stub, "Stub software interrupt: SoundBias (19)" );
				break;
			case GbaSwi.MidiKey2Freq: MidiKey2Freq(); break;
			case GbaSwi.SoundDriverGetJumpList:
				HleActive = false;
				return false;
			default:
				EmuLog.Write( LogCategory.Bios, LogLevel.Stub, "Stub software interrupt: {0:X2}", comment );
				break;
		}

		if ( useStall && BiosStall >= 18 )
		{
			BiosStall -= 18;
			Gba.Cpu.Cycles += BiosStall & 3;
			BiosStall &= ~3;
			HleActive = false;
			return false;
		}

		if ( useStall )
		{
			Gba.Cpu.Cycles += BiosStall;
		}

		HleActive = false;

		int region = (int)((Gba.Cpu.Gprs[15] >> 24) & 0xF);
		Gba.Cpu.Cycles += 45 + Gba.Memory.WaitstatesNonseq16[region];
		if ( Gba.Cpu.ThumbMode )
			Gba.Cpu.Cycles += Gba.Memory.WaitstatesNonseq16[region] + Gba.Memory.WaitstatesSeq16[region];
		else
			Gba.Cpu.Cycles += Gba.Memory.WaitstatesNonseq32[region] + Gba.Memory.WaitstatesSeq32[region];

		Gba.Memory.BiosPrefetch = 0xE3A02004;

		return true;
	}

	private void GetBiosChecksum()
	{
		Gba.Cpu.Registers[0] = 0xBAAE187F;
		Gba.Cpu.Registers[1] = 1;
		Gba.Cpu.Registers[3] = 0x4000;
	}

	private void RegisterRamReset()
	{
		uint flags = Gba.Cpu.Registers[0];
		var io = Gba.Io;

		io.Write16( 0x000, 0x0080 );

		if ( (flags & 0x01) != 0 )
			Gba.Memory.Wram.AsSpan( 0, 0x40000 ).Clear();
		if ( (flags & 0x02) != 0 )
			Gba.Memory.Iwram.AsSpan( 0, 0x7E00 ).Clear();
		if ( (flags & 0x04) != 0 )
			Array.Clear( Gba.Memory.PaletteRam );
		if ( (flags & 0x08) != 0 )
			Gba.Memory.Vram.AsSpan( 0, 0x18000 ).Clear();
		if ( (flags & 0x10) != 0 )
			Array.Clear( Gba.Memory.Oam );
		if ( (flags & 0x20) != 0 )
		{
			io.Write16( 0x128, 0 );
			io.Write16( 0x134, 0x8000 );
			io.Write16( 0x120, 0 );
			io.Write16( 0x140, 0 );
			io.Write16( 0x150, 0 );
			io.Write16( 0x152, 0 );
			io.Write16( 0x154, 0 );
			io.Write16( 0x156, 0 );
		}
		if ( (flags & 0x40) != 0 )
		{
			io.Write16( 0x060, 0 );
			io.Write16( 0x062, 0 );
			io.Write16( 0x064, 0 );
			io.Write16( 0x068, 0 );
			io.Write16( 0x06C, 0 );
			io.Write16( 0x070, 0 );
			io.Write16( 0x072, 0 );
			io.Write16( 0x074, 0 );
			io.Write16( 0x078, 0 );
			io.Write16( 0x07C, 0 );
			io.Write16( 0x080, 0 );
			io.Write16( 0x082, 0 );
			io.Write16( 0x084, 0 );
			io.Write16( 0x088, 0x0200 );
			Gba.Audio.ClearWaveRam();
		}
		if ( (flags & 0x80) != 0 )
		{
			io.Write16( 0x004, 0 );
			io.Write16( 0x006, 0 );
			io.Write16( 0x008, 0 );
			io.Write16( 0x00A, 0 );
			io.Write16( 0x00C, 0 );
			io.Write16( 0x00E, 0 );
			io.Write16( 0x010, 0 );
			io.Write16( 0x012, 0 );
			io.Write16( 0x014, 0 );
			io.Write16( 0x016, 0 );
			io.Write16( 0x018, 0 );
			io.Write16( 0x01A, 0 );
			io.Write16( 0x01C, 0 );
			io.Write16( 0x01E, 0 );
			io.Write16( 0x020, 0x0100 );
			io.Write16( 0x022, 0 );
			io.Write16( 0x024, 0 );
			io.Write16( 0x026, 0x0100 );
			io.Write16( 0x028, 0 );
			io.Write16( 0x02A, 0 );
			io.Write16( 0x02C, 0 );
			io.Write16( 0x02E, 0 );
			io.Write16( 0x030, 0x0100 );
			io.Write16( 0x032, 0 );
			io.Write16( 0x034, 0 );
			io.Write16( 0x036, 0x0100 );
			io.Write16( 0x038, 0 );
			io.Write16( 0x03A, 0 );
			io.Write16( 0x03C, 0 );
			io.Write16( 0x03E, 0 );
			io.Write16( 0x040, 0 );
			io.Write16( 0x042, 0 );
			io.Write16( 0x044, 0 );
			io.Write16( 0x046, 0 );
			io.Write16( 0x048, 0 );
			io.Write16( 0x04A, 0 );
			io.Write16( 0x04C, 0 );
			io.Write16( 0x050, 0 );
			io.Write16( 0x052, 0 );
			io.Write16( 0x054, 0 );
			for ( uint ch = 0; ch < 4; ch++ )
			{
				uint b = 0x0B0 + ch * 12;
				io.Write16( b, 0 );
				io.Write16( b + 2, 0 );
				io.Write16( b + 4, 0 );
				io.Write16( b + 6, 0 );
				io.Write16( b + 8, 0 );
				io.Write16( b + 10, 0 );
			}
			for ( uint t = 0; t < 4; t++ )
			{
				io.Write16( 0x100 + t * 4, 0 );
				io.Write16( 0x102 + t * 4, 0 );
			}
			io.Write16( 0x200, 0 );
			io.Write16( 0x202, 0xFFFF );
			io.Write16( 0x204, 0 );
			io.Write16( 0x208, 0 );
		}
	}
}
