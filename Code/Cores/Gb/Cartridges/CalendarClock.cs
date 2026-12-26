namespace Emulotl.Gb;

public abstract class CalendarClock : RealTimeClock
{
	public const int RegisterCount = 5;

	protected const int Seconds = 0;
	protected const int Minutes = 1;
	protected const int Hours = 2;
	protected const int Days = 3;
	protected const int High = 4;

	private const int SecondsPerDay = 24 * 60 * 60;

	protected readonly byte[] Time = new byte[RegisterCount];
	protected readonly byte[] Latched = new byte[RegisterCount];

	protected abstract bool IsRunning { get; }

	public void Latch() => Time.CopyTo( Latched, 0 );

	public override void DoSavestate( Savestate file )
	{
		base.DoSavestate( file );
		file.VarArray( Time );
		file.VarArray( Latched );
	}

	protected override void Advance( long now )
	{
		if ( !IsRunning )
			return;

		for ( ; LastSecond + SecondsPerDay < now; LastSecond += SecondsPerDay )
			AdvanceDay();
		for ( ; LastSecond < now; LastSecond++ )
			AdvanceSecond();
	}

	protected override void Invalidate() => Time[High] |= 0x80;

	protected abstract bool AdvanceHour();

	protected abstract void AdvanceDay();

	private void AdvanceSecond()
	{
		if ( ++Time[Seconds] != 60 )
			return;

		Time[Seconds] = 0;
		if ( ++Time[Minutes] != 60 )
			return;

		Time[Minutes] = 0;
		if ( AdvanceHour() )
			AdvanceDay();
	}
}
