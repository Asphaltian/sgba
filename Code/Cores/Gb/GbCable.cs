namespace Emulotl.Gb;

public sealed class GbCable
{
	private const int StepBudget = 4096;

	private readonly LinkedConsole _first;
	private readonly LinkedConsole _second;
	private int _lead;

	public GbCable( LinkedConsole first, LinkedConsole second )
	{
		_first = first;
		_second = second;
		Connect( CoreOf( first ), CoreOf( second ) );
		Connect( CoreOf( second ), CoreOf( first ) );
	}

	public void Unplug()
	{
		Disconnect( CoreOf( _first ) );
		Disconnect( CoreOf( _second ) );
		_first.Wake();
		_second.Wake();
	}

	public void Run( Gb core )
	{
		for ( int i = 0; i < StepBudget && !core.IsFrameDone; i++ )
		{
			LinkedConsole next = Next;
			if ( !CanStep( CoreOf( next ) ) )
				break;

			int cycles = CoreOf( next ).Step();
			_lead += next == _first ? cycles : -cycles;
		}

		(core == _first.Core ? _second : _first).Wake();
	}

	public bool IsWaiting( LinkedConsole console )
	{
		var core = (Gb)console.Core;
		return core.IsInFrame && !core.IsFrameDone && Next != console && !CanStep( CoreOf( Next ) );
	}

	private LinkedConsole Next => _lead > 0 ? _second : _first;

	private static Gb CoreOf( LinkedConsole console ) => (Gb)console.Core;

	private static bool CanStep( Gb core ) => core.IsInFrame && !core.IsFrameDone;

	private void Connect( Gb core, Gb partner )
	{
		core.Cable = this;
		core.Serial.Partner = partner.Serial;
		core.Infrared.Partner = partner.Infrared;
	}

	private static void Disconnect( Gb core )
	{
		core.Cable = null;
		core.Serial.Partner = null;
		core.Infrared.Partner = null;
	}
}
