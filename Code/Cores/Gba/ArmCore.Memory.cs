namespace Emulotl.Gba;

public partial class ArmCore
{
	private void AddNonseqCycles16()
	{
		int region = ActiveRegion;
		Cycles += Memory.WaitstatesNonseq16[region] - Memory.WaitstatesSeq16[region];
	}

	private void AddNonseqCycles32()
	{
		int region = ActiveRegion;
		Cycles += Memory.WaitstatesNonseq32[region] - Memory.WaitstatesSeq32[region];
	}

	private int AccessStall( uint address, int wait )
	{
		return address < GbaConstants.RomBase ? Memory.MemoryStall( wait ) : wait;
	}

	private void AddStall( uint address, int wait )
	{
		Cycles += AccessStall( address, wait );
	}

	internal int LoadStall32( uint address ) => AccessStall( address, Memory.AccessWait32( address ) + 2 );
	internal int LoadStall16( uint address ) => AccessStall( address, Memory.AccessWait16( address ) + 2 );
	internal int LoadStall8( uint address ) => AccessStall( address, Memory.AccessWait8( address ) + 2 );

	internal int StoreStall16( uint address )
	{
		if ( IsSram( address ) )
			return StoreStall8( address ) + 1;

		return AccessStall( address, (address >= GbaConstants.RomBase ? 0 : Memory.AccessWait16( address )) + 1 );
	}

	internal int StoreStall8( uint address )
	{
		uint region = address >> 24;
		int stall = region == 5 ? AccessStall( address, 1 ) : 0;
		int wait = region switch
		{
			2 => Memory.WaitstatesNonseq16[2],
			6 when !Memory.IsObjVram( address ) => Memory.AccessWait8( address ),
			0xE or 0xF => Memory.WaitstatesNonseq16[0xE],
			_ => 0
		};
		return stall + AccessStall( address, wait + 1 );
	}

	private static bool IsSram( uint address ) => address >> 24 is 0xE or 0xF;

	private uint Load32( uint address )
	{
		uint value = ReadWordRotated( address );
		Cycles += LoadStall32( address );
		return value;
	}

	private uint Load16( uint address )
	{
		uint value = Memory.Load16( address );
		Cycles += LoadStall16( address );
		return (address & 1) != 0 ? Ror( value, 8 ) : value;
	}

	private uint Load16Signed( uint address )
	{
		uint value = Load16( address );
		return (address & 1) != 0 ? (uint)(sbyte)value : (uint)(short)value;
	}

	private uint Load8( uint address )
	{
		uint value = Memory.Load8( address );
		Cycles += LoadStall8( address );
		return value;
	}

	private void Store32( uint address, uint value )
	{
		if ( IsSram( address ) )
		{
			Store8( address, (byte)(value >> (int)(8 * (address & 3))) );
			Cycles++;
			return;
		}

		Memory.Store32( address, value );
		AddStall( address, Memory.AccessWait32( address ) + 1 );
	}

	private void Store16( uint address, ushort value )
	{
		if ( IsSram( address ) )
			Memory.Store8( address, (byte)((address & 1) != 0 ? value >> 8 : value) );
		else
			Memory.Store16( address, value );

		Cycles += StoreStall16( address );
	}

	private void Store8( uint address, byte value )
	{
		Memory.Store8( address, value );
		Cycles += StoreStall8( address );
	}

	private uint LoadMultiple( uint address, uint mask, bool decrement, bool before )
	{
		uint offset = decrement ? unchecked((uint)-4) : 4u;
		uint size = decrement ? (uint)BitCount( mask ) << 2 : 0;
		if ( decrement )
			address -= size - 4;
		if ( before )
			address += offset;

		uint misalign = address & 3;
		uint region = address >> 24;
		if ( region < 0xE )
			address &= ~3u;
		int wait = Memory.SeqWait32( region ) - Memory.NonseqWait32( region );

		if ( mask == 0 )
		{
			Gprs[15] = LoadMultipleWord( region, address, ref wait );
			wait += 16;
			address += 64;
		}

		for ( int i = 0; mask >> i != 0; i++ )
		{
			if ( (mask & (1u << i)) == 0 )
				continue;

			Gprs[i] = LoadMultipleWord( region, address, ref wait );
			wait++;
			address += 4;
		}

		AddStall( address, wait + 1 );

		if ( before )
			address -= offset;
		if ( decrement )
			address -= size + 4;
		return address | misalign;
	}

	private uint LoadMultipleWord( uint region, uint address, ref int wait )
	{
		uint value = Memory.Load32( InRegion( region, address ) );
		if ( region is 0xE or 0xF )
			wait = Memory.WaitstatesNonseq16[region];
		else
			wait += Memory.SequentialWait32( region, address, wait );
		return value;
	}

	private uint StoreMultiple( uint address, uint mask, bool decrement, bool before )
	{
		uint offset = decrement ? unchecked((uint)-4) : 4u;
		uint size = decrement ? (uint)BitCount( mask ) << 2 : 0;
		if ( decrement )
			address -= size - 4;
		if ( before )
			address += offset;

		uint misalign = address & 3;
		uint region = address >> 24;
		if ( region < 0xE )
			address &= ~3u;
		int wait = Memory.SeqWait32( region ) - Memory.NonseqWait32( region );

		if ( mask == 0 )
		{
			StoreMultipleWord( region, address, Gprs[15] + (ThumbMode ? 2u : 4u), ref wait );
			wait += 16;
			address += 64;
		}

		for ( int i = 0; mask >> i != 0; i++ )
		{
			if ( (mask & (1u << i)) == 0 )
				continue;

			StoreMultipleWord( region, address, i == 15 ? Gprs[15] + 4 : Gprs[i], ref wait );
			wait++;
			address += 4;
		}

		AddStall( address, wait );

		if ( before )
			address -= offset;
		if ( decrement )
			address -= size + 4;
		return address | misalign;
	}

	private void StoreMultipleWord( uint region, uint address, uint value, ref int wait )
	{
		if ( region is 0xE or 0xF )
		{
			Store8( address, (byte)(value >> (int)(8 * (address & 3))) );
			return;
		}

		Memory.Store32( InRegion( region, address ), value );
		wait += Memory.SequentialWait32( region, address, wait );
	}

	private static uint InRegion( uint region, uint address )
	{
		return region is >= 8 and < 0xE ? address : (region << 24) | (address & 0x00FFFFFF);
	}
}
