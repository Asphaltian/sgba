namespace Emulotl;

public interface IConsoleLink
{
	bool PacesEveryConsole { get; }

	void Prepare( IEmulatorCore core, int slot ) { }

	void Attach( LinkedConsole console );

	void Disconnect( LinkedConsole console ) { }

	void Detach( LinkedConsole console );

	bool IsWaiting( LinkedConsole console );
}
