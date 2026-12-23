namespace Emulotl.Gba;

public class GbaTimerController
{
	public Gba Gba { get; }
	public GbaTimer[] Channels = new GbaTimer[4];

	private static readonly int[] PrescaleBits = [0, 6, 8, 10];

	public GbaTimerController( Gba gba )
	{
		Gba = gba;
		for ( int i = 0; i < 4; i++ )
		{
			int index = i;
			Channels[i] = new GbaTimer( new GbaTimingEvent( late => Update( index, late ), 0x20 + i, "timer" ) );
		}
	}

	public void Reset()
	{
		for ( int i = 0; i < 4; i++ )
			Channels[i].Reset();
	}

	private void Update( int index, long cyclesLate )
	{
		var timer = Channels[index];
		if ( timer.CountUp )
			timer.Counter = timer.Reload;
		else
			UpdateRegister( index, cyclesLate );

		if ( timer.DoIrq )
			Gba.Io.RaiseIrq( (GbaIrq)((int)GbaIrq.Timer0 << index), cyclesLate );

		if ( index < 2 )
			Gba.Audio.OnTimerOverflow( index, cyclesLate );

		if ( index < 3 )
		{
			var next = Channels[index + 1];
			if ( next.CountUp && next.Enabled )
			{
				next.Counter++;
				if ( next.Counter == 0 )
					Update( index + 1, cyclesLate );
			}
		}
	}

	private void UpdateRegister( int index, long cyclesLate )
	{
		var timer = Channels[index];
		if ( !timer.Enabled || timer.CountUp )
			return;

		int prescaleBits = PrescaleBits[timer.PrescaleBits];
		long tickMask = (1L << prescaleBits) - 1;
		long currentTime = (Gba.Timing.Now - cyclesLate) & ~tickMask;

		long tickIncrement = (currentTime - timer.LastEvent) >> prescaleBits;
		timer.LastEvent = currentTime;
		tickIncrement += timer.Counter;
		while ( tickIncrement >= 0x10000 )
			tickIncrement -= 0x10000 - timer.Reload;
		timer.Counter = (ushort)tickIncrement;

		tickIncrement = (0x10000 - tickIncrement) << prescaleBits;
		Gba.Timing.Schedule( timer.Event, (currentTime + tickIncrement) & ~tickMask );
	}

	public ushort ReadCounter( int index )
	{
		UpdateRegister( index, 2 );
		return Channels[index].Counter;
	}

	public void WriteControl( int index, ushort value )
	{
		var timer = Channels[index];
		UpdateRegister( index, 0 );

		bool wasEnabled = timer.Enabled;
		bool wasCountUp = timer.CountUp;
		int oldPrescaleBits = timer.PrescaleBits;

		value &= 0x00C7;
		timer.Control = value;
		timer.PrescaleBits = value & 3;
		timer.CountUp = index > 0 && (value & 0x04) != 0;
		timer.DoIrq = (value & 0x40) != 0;
		timer.Enabled = (value & 0x80) != 0;

		bool reschedule = false;
		if ( wasEnabled != timer.Enabled )
		{
			reschedule = true;
			if ( timer.Enabled )
				timer.Counter = timer.Reload;
		}
		else if ( wasCountUp != timer.CountUp || oldPrescaleBits != timer.PrescaleBits )
		{
			reschedule = true;
		}

		if ( !reschedule )
			return;

		Gba.Timing.Deschedule( timer.Event );
		if ( timer.Enabled && !timer.CountUp )
		{
			long tickMask = (1L << PrescaleBits[timer.PrescaleBits]) - 1;
			timer.LastEvent = Gba.Timing.Now & ~tickMask;
			UpdateRegister( index, 0 );
		}
	}
}

public class GbaTimer
{
	public GbaTimingEvent Event { get; }

	public ushort Reload;
	public ushort Counter;
	public ushort Control;

	public bool Enabled;
	public bool CountUp;
	public bool DoIrq;
	public int PrescaleBits;

	public long LastEvent;

	public GbaTimer( GbaTimingEvent timingEvent )
	{
		Event = timingEvent;
	}

	public void Reset()
	{
		Reload = Counter = Control = 0;
		Enabled = CountUp = DoIrq = false;
		PrescaleBits = 0;
		LastEvent = 0;
	}
}
