namespace Emulotl.Nds;

public enum SysEvent
{
	Lcd,
	Spu,
	Wifi,
	Rtc,

	DisplayFifo,
	CartRomTransfer9,
	CartSpiTransfer9,
	CartRomTransfer7,
	CartSpiTransfer7,
	SpiTransfer,
	Div,
	Sqrt,

	Count
}

public sealed partial class NDS
{
	private struct SchedEvent
	{
		public long Timestamp;
		public uint FuncID;
		public uint Param;
	}

	private const int MaxIterationCycles = 64;
	private const int IterationCycleMargin = 8;

	private readonly SchedEvent[] _schedList = new SchedEvent[(int)SysEvent.Count];
	private uint _schedMask;

	public int CurCPU;

	public long SysTimestamp { get; private set; }

	private void ResetScheduler()
	{
		SysTimestamp = 0;
		ARM9Timestamp = 0;
		ARM9Target = 0;
		ARM7Timestamp = 0;
		ARM7Target = 0;
		CurCPU = 0;
		Array.Clear( _schedList );
		_schedMask = 0;
	}

	private void DispatchEvent( SysEvent id, uint funcId, uint param )
	{
		switch ( id )
		{
			case SysEvent.Lcd: GPU.LcdEvent( funcId, param ); break;
			case SysEvent.Spu: SPU.Mix( param ); break;
			case SysEvent.Wifi: Wifi.USTimer( param ); break;
			case SysEvent.Rtc: RtcClockTimer( param ); break;
			case SysEvent.DisplayFifo: GPU.DisplayFIFO( param ); break;
			case SysEvent.CartRomTransfer9: CartSlot.Interfaces[0].RomEvent( funcId ); break;
			case SysEvent.CartSpiTransfer9: CartSlot.Interfaces[0].SPITransferDone(); break;
			case SysEvent.CartRomTransfer7: CartSlot.Interfaces[1].RomEvent( funcId ); break;
			case SysEvent.CartSpiTransfer7: CartSlot.Interfaces[1].SPITransferDone(); break;
			case SysEvent.SpiTransfer: SpiTransferDone(); break;
			case SysEvent.Div: DivDone(); break;
			case SysEvent.Sqrt: SqrtDone(); break;
		}
	}

	public void ScheduleEvent( SysEvent id, bool periodic, int delay, uint funcId = 0, uint param = 0 )
	{
		uint bit = 1u << (int)id;
		if ( (_schedMask & bit) != 0 )
			return;

		ref SchedEvent evt = ref _schedList[(int)id];

		if ( periodic )
			evt.Timestamp += delay;
		else if ( CurCPU == 0 )
			evt.Timestamp = (ARM9Timestamp >> ARM9ClockShift) + delay;
		else
			evt.Timestamp = ARM7Timestamp + delay;

		evt.FuncID = funcId;
		evt.Param = param;
		_schedMask |= bit;

		Reschedule( evt.Timestamp );
	}

	public void Reschedule( long target )
	{
		if ( CurCPU == 0 )
		{
			if ( target < (ARM9Target >> ARM9ClockShift) )
				ARM9Target = target << ARM9ClockShift;
		}
		else
		{
			if ( target < ARM7Target )
				ARM7Target = target;
		}
	}

	public void CancelEvent( SysEvent id ) => _schedMask &= ~(1u << (int)id);

	private long NextTarget()
	{
		long minEvent = long.MaxValue;

		uint mask = _schedMask;
		for ( int i = 0; mask != 0; i++, mask >>= 1 )
		{
			if ( (mask & 0x1) != 0 && _schedList[i].Timestamp < minEvent )
				minEvent = _schedList[i].Timestamp;
		}

		long max = SysTimestamp + MaxIterationCycles;

		if ( minEvent < max + IterationCycleMargin )
			return minEvent;

		return max;
	}

	private void RunSystem( long timestamp )
	{
		SysTimestamp = timestamp;

		uint mask = _schedMask;
		for ( int i = 0; mask != 0; i++, mask >>= 1 )
		{
			if ( (mask & 0x1) == 0 )
				continue;

			ref SchedEvent evt = ref _schedList[i];
			if ( evt.Timestamp <= SysTimestamp )
			{
				_schedMask &= ~(1u << i);
				DispatchEvent( (SysEvent)i, evt.FuncID, evt.Param );
			}
		}
	}

	private long NextTargetSleep()
	{
		long minEvent = long.MaxValue;

		if ( (_schedMask & (1u << (int)SysEvent.Spu)) != 0 )
			minEvent = Math.Min( minEvent, _schedList[(int)SysEvent.Spu].Timestamp );
		if ( (_schedMask & (1u << (int)SysEvent.Rtc)) != 0 )
			minEvent = Math.Min( minEvent, _schedList[(int)SysEvent.Rtc].Timestamp );

		return minEvent;
	}

	private void RunSystemSleep( long timestamp )
	{
		long offset = timestamp - SysTimestamp;
		SysTimestamp = timestamp;

		uint mask = _schedMask;
		for ( int i = 0; mask != 0; i++, mask >>= 1 )
		{
			if ( (mask & 0x1) == 0 )
				continue;

			ref SchedEvent evt = ref _schedList[i];
			if ( evt.Timestamp > SysTimestamp )
				continue;

			if ( i == (int)SysEvent.Rtc )
			{
				_schedMask &= ~(1u << i);
				DispatchEvent( SysEvent.Rtc, evt.FuncID, evt.Param );
			}
			else
			{
				evt.Timestamp += offset;
			}
		}
	}
}
