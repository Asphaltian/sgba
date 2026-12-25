namespace Emulotl.Gba;

public sealed class GbaLinkCable : IConsoleLink
{
	private sealed class LockstepUser( LinkedConsole console ) : ILockstepUser
	{
		public void Sleep() { }

		public void Wake() => console.Wake();

		public int RequestedId() => console.Slot;

		public void PlayerIdChanged( int id ) { }
	}

	private readonly GbaSioLockstepCoordinator _coordinator = new();
	private readonly Dictionary<LinkedConsole, GbaSioLockstepDriver> _drivers = [];

	public bool PacesEveryConsole => false;

	public void Attach( LinkedConsole console )
	{
		var driver = new GbaSioLockstepDriver( new LockstepUser( console ) );
		_drivers.Add( console, driver );
		_coordinator.Attach( driver );
		((Gba)console.Core).Io.SetSioDriver( driver );
	}

	public void Detach( LinkedConsole console )
	{
		if ( !_drivers.Remove( console, out GbaSioLockstepDriver driver ) )
			return;

		((Gba)console.Core).Io.SetSioDriver( null );
		_coordinator.Detach( driver );
	}

	public bool IsWaiting( LinkedConsole console )
	{
		var core = (Gba)console.Core;
		return !core.IsRunning || core.Io.LockstepBlocked;
	}
}
