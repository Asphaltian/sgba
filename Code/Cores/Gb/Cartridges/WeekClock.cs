using System.Buffers.Binary;

namespace Emulotl.Gb;

public sealed class WeekClock : CalendarClock
{
	private const int SavedRegisters = 4;
	private const int HeaderSize = 8;
	private const int SaveSize = HeaderSize + sizeof( ulong ) + SavedRegisters;
	private const int StateOffset = 6;
	private const int Running = 4;
	private const int Overflow = 8;
	private const int HourBits = 0x1F;
	private const int Weekday = 0x20;

	private byte _state;

	private static readonly byte[] Magic = "TPP1\x01\0"u8.ToArray();

	public byte State => _state;

	protected override bool IsRunning => (_state & Running) != 0;

	public byte ReadLatched( int register ) => Latched[register];

	public void WriteLatched( int register, byte value ) => Latched[register] = value;

	public void SetFromLatched() => Latched.CopyTo( Time, 0 );

	public void ClearOverflow() => _state &= unchecked((byte)~Overflow);

	public void Stop()
	{
		Advance( Now );
		_state &= unchecked((byte)~Running);
	}

	public void Start()
	{
		if ( !IsRunning )
			LastSecond = Now;
		_state |= Running;
	}

	public override byte[] Save()
	{
		byte[] data = new byte[SaveSize];
		Magic.CopyTo( data, 0 );
		data[StateOffset] = _state;
		BinaryPrimitives.WriteInt64LittleEndian( data.AsSpan( HeaderSize ), Now );
		for ( int i = 0; i < SavedRegisters; i++ )
			data[HeaderSize + sizeof( ulong ) + i] = Time[i ^ 3];
		return data;
	}

	public override void DoSavestate( Savestate file )
	{
		base.DoSavestate( file );
		file.Var( ref _state );
	}

	protected override bool TryLoad( ReadOnlySpan<byte> data )
	{
		if ( data.Length < SaveSize )
			return false;

		_state = data[StateOffset];
		LastSecond = BinaryPrimitives.ReadInt64LittleEndian( data[HeaderSize..] );
		for ( int i = 0; i < SavedRegisters; i++ )
			Time[i ^ 3] = data[HeaderSize + sizeof( ulong ) + i];
		return true;
	}

	protected override bool AdvanceHour()
	{
		int hour = Time[Hours] + 1 & HourBits;
		Time[Hours] = (byte)(Time[Hours] & ~HourBits | (hour == 24 ? 0 : hour));
		return hour == 24;
	}

	protected override void AdvanceDay()
	{
		Time[Hours] += Weekday;
		if ( Time[Hours] / Weekday != 7 )
			return;

		Time[Hours] &= HourBits;
		if ( ++Time[Days] == 0 )
			_state |= Overflow;
	}
}
