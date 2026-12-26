using System.Buffers.Binary;

namespace Emulotl.Gb;

public sealed class DayClock : CalendarClock
{
	private const int HighDay = 1;
	private const int Halted = 0x40;
	private const int Overflow = 0x80;
	private const int RegistersSize = RegisterCount * sizeof( uint );
	private const int SaveSize = RegistersSize * 2 + sizeof( ulong );
	private const int ShortSaveSize = RegistersSize * 2 + sizeof( uint );
	private const long EarliestGame = 852076800;

	protected override bool IsRunning => (Time[High] & Halted) == 0;

	public byte ReadLatched( int register )
	{
		Latched[register] &= register switch
		{
			Seconds or Minutes => 0x3F,
			Hours => 0x1F,
			High => 0xC1,
			_ => 0xFF
		};
		return Latched[register];
	}

	public void Write( int register, byte value )
	{
		if ( register >= RegisterCount )
			return;

		if ( register == High && ((Time[High] ^ value) & Halted) != 0 )
		{
			Advance( Now );
			LastSecond = Now;
		}

		if ( register == Seconds )
			RestartSecond();
		Time[register] = value;
	}

	public override byte[] Save()
	{
		byte[] data = new byte[SaveSize];
		for ( int i = 0; i < RegisterCount; i++ )
		{
			data[i * sizeof( uint )] = Time[i];
			data[RegistersSize + i * sizeof( uint )] = Latched[i];
		}

		BinaryPrimitives.WriteInt64LittleEndian( data.AsSpan( RegistersSize * 2 ), Now );
		return data;
	}

	protected override bool TryLoad( ReadOnlySpan<byte> data )
	{
		if ( data.Length is not (SaveSize or ShortSaveSize) )
			return false;

		for ( int i = 0; i < RegisterCount; i++ )
		{
			Time[i] = data[i * sizeof( uint )];
			Latched[i] = data[RegistersSize + i * sizeof( uint )];
		}

		ReadOnlySpan<byte> second = data[(RegistersSize * 2)..];
		LastSecond = data.Length == SaveSize ? BinaryPrimitives.ReadInt64LittleEndian( second ) : BinaryPrimitives.ReadUInt32LittleEndian( second );
		return LastSecond >= EarliestGame;
	}

	protected override bool AdvanceHour()
	{
		if ( ++Time[Hours] != 24 )
			return false;

		Time[Hours] = 0;
		return true;
	}

	protected override void AdvanceDay()
	{
		if ( ++Time[Days] != 0 )
			return;

		if ( (Time[High] & HighDay) != 0 )
			Time[High] |= Overflow;
		Time[High] ^= HighDay;
	}
}
