namespace Emulotl.Switch;

public sealed class LibraryAppletAccessor( SwitchConsole console, uint id ) : Service
{
	private const uint Cancelled = 128 | 22 << 9;
	private const uint NoData = 128 | 3 << 9;
	private const uint InvalidParameters = 128 | 506 << 9;

	private readonly AppletSession _session = new( console.Kernel );
	private LibraryApplet _applet;
	private uint _result;

	public override uint Handle( IpcCall call )
	{
		switch ( call.Command )
		{
			case 0:
				return Give( call, _session.StateChanged );
			case 1:
				return Reply( call, _applet is { IsRunning: false } );
			case 10:
				_applet = LibraryApplet.Create( id, _session );
				console.Applets.Add( _applet );
				_applet.Start();
				return 0;
			case 20:
			case 25:
				if ( _applet is { IsRunning: true } )
				{
					_result = Cancelled;
					_applet.Exit();
				}

				return 0;
			case 30:
				return _result;
			case 50:
			case 60:
			case 90:
			case 150:
				return 0;
			case 100:
				return Receive( call, false );
			case 101:
				return Pop( call, _session.Output );
			case 103:
				return Receive( call, true );
			case 104:
				return Pop( call, _session.InteractiveOutput );
			case 105:
				return Give( call, _session.Output.Ready );
			case 106:
				return Give( call, _session.InteractiveOutput.Ready );
			case 110:
				return Reply( call, false );
			case 120:
			case 160:
				return Reply( call, 0ul );
			default:
				return Unsupported( call );
		}
	}

	public override void OnClosed() => _applet?.Exit();

	private uint Receive( IpcCall call, bool isInteractive )
	{
		if ( call.GetService<AppletStorage>( 0 ) is not { } storage )
			return InvalidParameters;

		if ( isInteractive )
			_applet?.Receive( storage.Data );
		else
			_session.Arguments.Add( storage.Data );
		return 0;
	}

	private static uint Pop( IpcCall call, AppletChannel channel ) => channel.TryPop( out byte[] data ) ? Open( call, new AppletStorage( data ) ) : NoData;
}
