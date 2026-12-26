using System.Buffers.Binary;

namespace Emulotl.Gb;

public sealed class MinuteClock : RealTimeClock
{
	private const int MinutesPerDay = 24 * 60;
	private const int SaveSize = 17;
	private const int FirstDay = 3;
	private const int FirstUnused = 7;
	private const int AlarmMinutes = 0x58;
	private const int AlarmDays = 0x5B;
	private const int AlarmSwitch = 0x5F;

	private ushort _minutes;
	private ushort _days;
	private ushort _alarmMinutes;
	private ushort _alarmDays;
	private bool _isAlarmOn;

	public bool TryRead( int index, out byte digit )
	{
		digit = (byte)((index < FirstDay ? _minutes >> index * 4 : _days >> (index - FirstDay) * 4) & 0xF);
		return index < FirstUnused;
	}

	public bool Write( int index, int digit )
	{
		switch ( index )
		{
			case < FirstDay:
				SetDigit( ref _minutes, index, digit );
				return false;
			case < FirstUnused:
				SetDigit( ref _days, index - FirstDay, digit );
				return false;
			case >= AlarmMinutes and < AlarmDays:
				SetDigit( ref _alarmMinutes, index - AlarmMinutes, digit );
				return true;
			case >= AlarmDays and < AlarmSwitch:
				SetDigit( ref _alarmDays, index - AlarmDays, digit );
				return true;
			case AlarmSwitch:
				_isAlarmOn = (digit & 1) != 0;
				return true;
			default:
				return false;
		}
	}

	public override byte[] Save()
	{
		byte[] data = new byte[SaveSize];
		BinaryPrimitives.WriteInt64LittleEndian( data, LastSecond );
		BinaryPrimitives.WriteUInt16LittleEndian( data.AsSpan( 8 ), _minutes );
		BinaryPrimitives.WriteUInt16LittleEndian( data.AsSpan( 10 ), _days );
		BinaryPrimitives.WriteUInt16LittleEndian( data.AsSpan( 12 ), _alarmMinutes );
		BinaryPrimitives.WriteUInt16LittleEndian( data.AsSpan( 14 ), _alarmDays );
		data[16] = (byte)(_isAlarmOn ? 1 : 0);
		return data;
	}

	public override void DoSavestate( Savestate file )
	{
		base.DoSavestate( file );
		file.Var( ref _minutes );
		file.Var( ref _days );
		file.Var( ref _alarmMinutes );
		file.Var( ref _alarmDays );
		file.Var( ref _isAlarmOn );
	}

	protected override bool TryLoad( ReadOnlySpan<byte> data )
	{
		if ( data.Length < SaveSize )
			return false;

		LastSecond = BinaryPrimitives.ReadInt64LittleEndian( data );
		_minutes = BinaryPrimitives.ReadUInt16LittleEndian( data[8..] );
		_days = BinaryPrimitives.ReadUInt16LittleEndian( data[10..] );
		_alarmMinutes = BinaryPrimitives.ReadUInt16LittleEndian( data[12..] );
		_alarmDays = BinaryPrimitives.ReadUInt16LittleEndian( data[14..] );
		_isAlarmOn = data[16] != 0;
		return true;
	}

	protected override void Invalidate()
	{
		_days = 0xFFFF;
		_minutes = 0xFFF;
		_isAlarmOn = false;
	}

	protected override void Advance( long now )
	{
		for ( ; LastSecond / 60 < now / 60; LastSecond += 60 )
		{
			if ( ++_minutes != MinutesPerDay )
				continue;

			_days++;
			_minutes = 0;
		}
	}

	private static void SetDigit( ref ushort value, int digit, int bits )
	{
		int shift = digit * 4;
		value = (ushort)(value & ~(0xF << shift) | bits << shift);
	}
}
