using System.Threading;

namespace Emulotl.Switch;

public sealed class AppletStack( AppletMessages messages )
{
	private readonly List<LibraryApplet> _running = new();
	private SystemPrompt _prompt;

	public SystemPrompt Prompt => Interlocked.CompareExchange( ref _prompt, null, null );

	public void Add( LibraryApplet applet ) => _running.Add( applet );

	public void Update()
	{
		bool isCovered = false;
		SystemPrompt prompt = null;
		for ( int i = _running.Count - 1; i >= 0; i-- )
		{
			LibraryApplet applet = _running[i];
			applet.Update();
			if ( !applet.IsRunning )
			{
				_running.RemoveAt( i );
				continue;
			}

			isCovered |= applet.IsCovering;
			prompt ??= applet.Prompt;
		}

		messages.SetFocus( !isCovered );
		Interlocked.Exchange( ref _prompt, prompt );
	}
}
