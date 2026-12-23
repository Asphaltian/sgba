namespace Emulotl.Gba;

public partial class GbaMemory
{
	internal const int VideoStallA2 = 0x100;
	internal const int VideoStallA3 = 0x200;
	internal const int VideoStallB = 0x400;

	private static readonly ushort[] VideoStalls =
	[
		0x011 | VideoStallA3,
		0x022 | VideoStallA3,
		0x044 | VideoStallA2,
		0x088 | VideoStallA2 | VideoStallB,

		0x011 | VideoStallA3,
		0x022 | VideoStallA3,
		0x044 | VideoStallA2,
		0x088 | VideoStallA2 | VideoStallB,

		VideoStallA3,
		VideoStallA3,
		VideoStallA2,
		VideoStallA2 | VideoStallB,

		0x010 | VideoStallA3,
		0x020 | VideoStallA3,
		0x040 | VideoStallA2,
		0x080 | VideoStallA2 | VideoStallB,

		VideoStallA3,
		VideoStallA3,
		VideoStallA2,
		VideoStallA2 | VideoStallB,

		0x011 | VideoStallA3,
		0x022 | VideoStallA3,
		0x044 | VideoStallA2,
		0x088 | VideoStallA2 | VideoStallB,

		VideoStallA3,
		VideoStallA3,
		VideoStallA2,
		VideoStallA2 | VideoStallB,

		0x010 | VideoStallA3,
		0x020 | VideoStallA3,
		0x040 | VideoStallA2,
		0x080 | VideoStallA2 | VideoStallB,
	];

	public int SeqWait32( uint region ) => region < 16 ? WaitstatesSeq32[region] : 0;
	public int NonseqWait32( uint region ) => region < 16 ? WaitstatesNonseq32[region] : 0;

	public bool IsObjVram( uint address ) => (address & 0x1FFFF) >= ((Gba.Video.DispCnt & 7) >= 3 ? 0x14000u : 0x10000u);

	public int AccessWait8( uint address )
	{
		uint region = address >> 24;
		if ( region == 6 )
			return Gba.Video.StallMask != 0 && !IsBadVram( address ) ? VideoStall( 0, 0 ) : 0;

		return region == 2 || region is >= 8 and < 16 ? WaitstatesNonseq16[region] : 0;
	}

	public int AccessWait16( uint address )
	{
		return address >> 24 == 6 && IsObjVram( address ) ? 0 : AccessWait8( address );
	}

	public int AccessWait32( uint address )
	{
		uint region = address >> 24;
		if ( region == 6 )
			return VramWait32( address, 0 );

		if ( region is 0xE or 0xF )
			return WaitstatesNonseq16[region];

		return NonseqWait32( region );
	}

	public int SequentialWait32( uint region, uint address, int wait )
	{
		if ( region == 6 )
			return VramWait32( address, wait );

		return SeqWait32( region is >= 8 and < 0xE ? address >> 24 : region );
	}

	private int VramWait32( uint address, int wait )
	{
		return Gba.Video.StallMask != 0 && !IsObjVram( address ) ? 1 + VideoStall( wait + 1, 1 ) : 1;
	}

	private bool IsBadVram( uint address )
	{
		return (address & 0x1C000) == 0x18000 && (Gba.Video.DispCnt & 7) >= 3;
	}

	private int VideoStall( int wait, int extra )
	{
		int until = (int)(Gba.Video.NextEvent - Gba.Timing.Now);
		int period = -until & 0x1F;
		int stall = until;

		for ( int i = 0; i < 16; i++ )
		{
			if ( (VideoStalls[(period + i) & 0x1F] & Gba.Video.StallMask) != 0 )
				continue;

			if ( extra == 0 )
			{
				stall = i;
				break;
			}
			extra--;
		}

		return Math.Max( stall - wait, 0 );
	}

	public int MemoryStall( int wait )
	{
		int region = Gba.Cpu.ActiveRegion;
		if ( region < 8 || !Prefetch )
			return wait;

		uint pc = Gba.Cpu.Gprs[15];
		int previousLoads = 0;
		int maxLoads = 8;
		uint distance = LastPrefetchedPc - pc;
		if ( distance < 16 )
		{
			previousLoads = (int)(distance >> 1);
			maxLoads -= previousLoads;
		}

		int seq = WaitstatesSeq16[region];
		int stall = seq + 1;
		int loads = 1;

		while ( stall < wait && loads < maxLoads )
		{
			stall += seq;
			loads++;
		}

		LastPrefetchedPc = pc + (uint)(2 * (loads + previousLoads - 1));

		if ( stall > wait )
			wait = stall;

		wait -= WaitstatesNonseq16[region] - seq;
		return wait - stall;
	}

	public void AdjustEwramWaitstates( ushort value )
	{
		int wait = 15 - ((value >> 8) & 0xF);
		if ( wait == 0 )
		{
			EmuLog.Write( LogCategory.Memory, LogLevel.GameError, "Cannot set EWRAM to 0 waitstates" );
			return;
		}

		WaitstatesNonseq16[2] = WaitstatesSeq16[2] = wait;
		WaitstatesNonseq32[2] = WaitstatesSeq32[2] = 2 * wait + 1;
	}
}
