namespace Emulotl.Gba;

public class GbaDmaController
{
	private const int CompletePending = unchecked((int)0x80000000);
	private static readonly int[] OffsetDir = [1, -1, 0, 1];

	public Gba Gba { get; }
	public GbaDma[] Channels = new GbaDma[4];

	public int ActiveDma = -1;
	public bool CpuBlocked;
	public int PerformingDma;
	public uint BlockPc;

	private readonly GbaTimingEvent _event;

	public GbaDmaController( Gba gba )
	{
		Gba = gba;
		for ( int i = 0; i < 4; i++ )
			Channels[i] = new GbaDma( i );
		_event = new GbaTimingEvent( OnDmaEvent, 0x40, "dma" );
	}

	public void Reset()
	{
		for ( int i = 0; i < 4; i++ )
			Channels[i].Reset();
		ActiveDma = -1;
		CpuBlocked = false;
		PerformingDma = 0;
		BlockPc = 0;
	}

	public void WriteControl( int channel, ushort value )
	{
		var dma = Channels[channel];
		bool wasEnabled = dma.Enabled;

		dma.Reg = (ushort)(value & (channel < 3 ? 0xF7E0 : 0xFFE0));

		uint width = dma.Width;
		if ( dma.Source >= GbaConstants.RomBase && dma.Source < GbaConstants.SramBase )
			dma.SourceOffset = (int)width;
		else
			dma.SourceOffset = OffsetDir[dma.SourceControl] * (int)width;
		dma.DestOffset = OffsetDir[dma.DestControl] * (int)width;

		if ( (dma.Reg & 0x0800) != 0 )
			EmuLog.Write( LogCategory.Dma, LogLevel.Stub, "DRQ not implemented" );

		if ( wasEnabled || !dma.Enabled )
			return;

		dma.NextSource = dma.Source;
		dma.NextDest = dma.Dest;
		dma.ReloadCount();

		if ( (dma.NextSource & (width - 1)) != 0 )
			EmuLog.Write( LogCategory.Dma, LogLevel.GameError, "Misaligned DMA source address: 0x{0:X8}", dma.NextSource );
		if ( (dma.NextDest & (width - 1)) != 0 )
			EmuLog.Write( LogCategory.Dma, LogLevel.GameError, "Misaligned DMA destination address: 0x{0:X8}", dma.NextDest );

		if ( EmuLog.FilterTest( LogLevel.Info ) )
			EmuLog.Write( LogCategory.Dma, LogLevel.Info, $"Starting DMA {channel} 0x{dma.NextSource:X8} -> 0x{dma.NextDest:X8} ({dma.Reg:X4}:{dma.Count & 0xFFFF:X4})" );

		dma.NextSource &= ~(width - 1);
		dma.NextDest &= ~(width - 1);

		if ( dma.Timing == GbaDmaTiming.Now )
		{
			dma.NextCount = dma.Count;
			dma.When = Gba.Timing.Now + 3;
			Update();
		}
	}

	public void RunHblank( long cycles ) => RunTiming( GbaDmaTiming.Hblank, cycles );
	public void RunVblank( long cycles ) => RunTiming( GbaDmaTiming.Vblank, cycles );

	private void RunTiming( GbaDmaTiming timing, long cycles )
	{
		bool found = false;
		for ( int i = 0; i < 4; i++ )
		{
			var dma = Channels[i];
			if ( !dma.Enabled || dma.Timing != timing )
				continue;

			dma.When = Gba.Timing.Now + 3 + cycles;
			if ( dma.NextCount == 0 )
				dma.NextCount = dma.Count;
			found = true;
		}

		if ( found )
			Update();
	}

	public void RunDisplayStart( long cycles )
	{
		var dma = Channels[3];
		if ( !dma.Enabled || dma.Timing != GbaDmaTiming.Custom )
			return;

		dma.When = Gba.Timing.Now + 3 + cycles;
		if ( dma.NextCount == 0 )
			dma.NextCount = dma.Count;
		Update();
	}

	public void RunFifo( int channel, long cyclesLate )
	{
		var dma = Channels[channel];
		if ( dma.Timing != GbaDmaTiming.Custom )
			return;

		dma.When = Gba.Timing.Now - cyclesLate;
		dma.NextCount = 4;
		RecalculateCycles();

		dma.Reg = (ushort)((dma.Reg & ~0x0060) | 0x0040 | 0x0400);
		dma.DestOffset = 0;
		if ( dma.SourceOffset > 0 )
			dma.SourceOffset = 4;
		else if ( dma.SourceOffset < 0 )
			dma.SourceOffset = -4;

		Gba.Audio.SetFifoDmaSource( dma.Dest, channel );
		Update();
	}

	private void OnDmaEvent( long cyclesLate )
	{
		int number = ActiveDma;
		var dma = Channels[number];

		if ( dma.NextCount == dma.Count )
			dma.When = Gba.Timing.Now;

		if ( (dma.NextCount & 0xFFFFF) != 0 )
		{
			Service( number, dma );
			return;
		}

		dma.NextCount = 0;
		bool noRepeat = (dma.Reg & 0x0200) == 0;
		noRepeat |= dma.Timing == GbaDmaTiming.Now;
		noRepeat |= number == 3 && dma.Timing == GbaDmaTiming.Custom && Gba.Video.VCount == GbaConstants.VisibleLines + 1;
		if ( noRepeat )
		{
			dma.Reg &= 0x7FFF;
			Gba.Memory.Io[(0xBA + number * 12) >> 1] &= 0x7FE0;
		}
		else
			dma.ReloadCount();

		if ( dma.DestControl == 3 )
			dma.NextDest = dma.Dest;

		if ( (dma.Reg & 0x4000) != 0 )
			Gba.Io.RaiseIrq( (GbaIrq)((int)GbaIrq.Dma0 << number), cyclesLate );

		Update();
	}

	public void Update()
	{
		long leastTime = long.MaxValue;
		ActiveDma = -1;

		for ( int i = 0; i < 4; i++ )
		{
			var dma = Channels[i];
			if ( dma.Enabled && dma.NextCount != 0 && (ActiveDma == -1 || dma.When < leastTime) )
			{
				leastTime = dma.When;
				ActiveDma = i;
			}
		}

		if ( ActiveDma >= 0 )
		{
			BlockPc = Gba.Cpu.FetchPc;
			Gba.Timing.Schedule( _event, leastTime );
		}
		else
		{
			CpuBlocked = false;
		}
	}

	private void Service( int number, GbaDma dma )
	{
		uint width = dma.Width;
		uint source = dma.NextSource;
		uint dest = dma.NextDest;
		int sourceRegion = (int)(source >> 24);
		int destRegion = (int)(dest >> 24);
		int cycles = 2;

		CpuBlocked = true;
		PerformingDma = 1 | (number << 1);

		var memory = Gba.Memory;
		if ( dma.Count == dma.NextCount )
		{
			if ( width == 4 )
			{
				cycles += memory.WaitstatesNonseq32[sourceRegion] + memory.WaitstatesNonseq32[destRegion];
				dma.Cycles = memory.WaitstatesSeq32[sourceRegion] + memory.WaitstatesSeq32[destRegion];
			}
			else
			{
				if ( source >= GbaConstants.EwramBase )
					dma.Latch = memory.Load32( source );
				cycles += memory.WaitstatesNonseq16[sourceRegion] + memory.WaitstatesNonseq16[destRegion];
				dma.Cycles = memory.WaitstatesSeq16[sourceRegion] + memory.WaitstatesSeq16[destRegion];
			}
		}
		else
		{
			cycles += dma.Cycles;
		}
		dma.When += cycles;

		if ( width == 4 )
		{
			if ( source >= GbaConstants.EwramBase )
				dma.Latch = memory.Load32( source );
			memory.Store32( dest, dma.Latch );
			Gba.Cpu.OpenBusPrefetch = dma.Latch;
		}
		else
		{
			if ( sourceRegion == 0xD && Gba.Savedata.IsEeprom )
			{
				dma.Latch = Gba.Savedata.ReadEEPROM();
				dma.Latch |= dma.Latch << 16;
			}
			else if ( source >= GbaConstants.EwramBase )
			{
				dma.Latch = memory.Load16( source );
				dma.Latch |= dma.Latch << 16;
			}

			if ( destRegion == 0xD )
			{
				Gba.Savedata.WriteEEPROM( (ushort)dma.Latch, dma.NextCount );
			}
			else
			{
				memory.Store16( dest, (ushort)(dma.Latch >> (int)(8 * (dest & 2))) );
			}

			Gba.Cpu.OpenBusPrefetch = (dma.Latch & 0xFFFF) | (dma.Latch << 16);
		}

		dma.NextSource += (uint)dma.SourceOffset;
		dma.NextDest += (uint)dma.DestOffset;

		int nextSourceRegion = (int)(dma.NextSource >> 24);
		int nextDestRegion = (int)(dma.NextDest >> 24);
		if ( sourceRegion != nextSourceRegion || destRegion != nextDestRegion )
		{
			if ( dma.NextSource >= GbaConstants.RomBase && dma.NextSource < GbaConstants.SramBase )
				dma.SourceOffset = (int)width;
			else
				dma.SourceOffset = OffsetDir[dma.SourceControl] * (int)width;

			UpdateSequentialCycles( dma );
		}
		dma.NextCount--;

		PerformingDma = 0;

		for ( int i = 0; i < 4; i++ )
		{
			var other = Channels[i];
			if ( other.Enabled && other.NextCount != 0 && other.When < dma.When )
				other.When = dma.When;
		}

		if ( dma.NextCount == 0 )
		{
			dma.NextCount = CompletePending;
			if ( sourceRegion < 8 || destRegion < 8 )
				dma.When += 2;
		}

		Update();
	}

	public void RecalculateCycles()
	{
		for ( int i = 0; i < 4; i++ )
		{
			if ( Channels[i].Enabled )
				UpdateSequentialCycles( Channels[i] );
		}
	}

	private void UpdateSequentialCycles( GbaDma dma )
	{
		int sourceRegion = (int)(dma.NextSource >> 24) & 0xF;
		int destRegion = (int)(dma.NextDest >> 24) & 0xF;
		int[] waitstates = dma.Width == 4 ? Gba.Memory.WaitstatesSeq32 : Gba.Memory.WaitstatesSeq16;
		dma.Cycles = waitstates[sourceRegion] + waitstates[destRegion];
	}
}

public enum GbaDmaTiming
{
	Now,
	Vblank,
	Hblank,
	Custom
}

public class GbaDma
{
	private static readonly uint[] SourceMask = [0x07FFFFFEu, 0x0FFFFFFEu, 0x0FFFFFFEu, 0x0FFFFFFEu];
	private static readonly uint[] DestMask = [0x07FFFFFEu, 0x07FFFFFEu, 0x07FFFFFEu, 0x0FFFFFFEu];

	public int Index { get; }
	public ushort SrcLow, SrcHigh;
	public ushort DstLow, DstHigh;
	public ushort CntLo;
	public ushort Reg;

	public uint NextSource;
	public uint NextDest;
	public int NextCount;
	public int Count;
	public uint Latch;

	public long When;
	public int Cycles;

	public int SourceOffset;
	public int DestOffset;

	public uint Source => (uint)(SrcLow | (SrcHigh << 16)) & SourceMask[Index];
	public uint Dest => (uint)(DstLow | (DstHigh << 16)) & DestMask[Index];
	public bool Enabled => (Reg & 0x8000) != 0;
	public uint Width => (Reg & 0x0400) != 0 ? 4u : 2u;
	public int SourceControl => (Reg >> 7) & 3;
	public int DestControl => (Reg >> 5) & 3;
	public GbaDmaTiming Timing => (GbaDmaTiming)((Reg >> 12) & 3);

	public GbaDma( int index )
	{
		Index = index;
		Reset();
	}

	public void ReloadCount()
	{
		Count = Index == 3 ? CntLo : CntLo & 0x3FFF;
		if ( Count == 0 )
			Count = Index == 3 ? 0x10000 : 0x4000;
	}

	public void Reset()
	{
		SrcLow = SrcHigh = DstLow = DstHigh = CntLo = Reg = 0;
		NextSource = NextDest = 0;
		NextCount = 0;
		Count = Index == 3 ? 0x10000 : 0x4000;
		Latch = 0;
		When = 0;
		Cycles = 0;
		SourceOffset = DestOffset = 0;
	}
}
