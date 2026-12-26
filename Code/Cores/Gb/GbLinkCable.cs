namespace Emulotl.Gb;

public sealed class GbLinkCable : IConsoleLink
{
	private readonly List<LinkedConsole> _consoles = [];

	public bool PacesEveryConsole => false;

	public void Attach( LinkedConsole console )
	{
		_consoles.Add( console );
		if ( _consoles.Find( other => other.Slot == (console.Slot ^ 1) ) is not { } partner )
			return;

		object partnerLock = ((Gb)partner.Core).RunLock;
		((Gb)console.Core).RunLock = partnerLock;
		lock ( partnerLock )
			_ = new GbCable( partner, console );
	}

	public void Detach( LinkedConsole console )
	{
		_consoles.Remove( console );
		var core = (Gb)console.Core;
		lock ( core.RunLock )
			core.Cable?.Unplug();
		core.RunLock = new object();
	}

	public bool IsWaiting( LinkedConsole console ) => ((Gb)console.Core).Cable?.IsWaiting( console ) == true;
}
