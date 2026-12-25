namespace Emulotl.Nds;

public sealed class NdsLocalWireless : IConsoleLink
{
	private readonly LocalMP _mp = new();

	private readonly HashSet<int> _consoleIds = [];

	public bool PacesEveryConsole => true;

	public void Prepare( IEmulatorCore core, int slot )
	{
		int id = slot;
		while ( _consoleIds.Contains( id ) )
			id = (id + 1) % LocalMP.MaxInstances;

		((NDS)core).ConsoleId = id;
	}

	public void Attach( LinkedConsole console )
	{
		var core = (NDS)console.Core;
		_consoleIds.Add( core.ConsoleId );
		core.Wifi.SetMultiplayer( _mp, core.ConsoleId );
	}

	public void Disconnect( LinkedConsole console ) => _mp.End( ((NDS)console.Core).ConsoleId );

	public void Detach( LinkedConsole console )
	{
		var core = (NDS)console.Core;
		core.Wifi.SetMultiplayer( null, core.ConsoleId );
		_consoleIds.Remove( core.ConsoleId );
	}

	public bool IsWaiting( LinkedConsole console ) => false;
}
