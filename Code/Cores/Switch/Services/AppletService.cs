namespace Emulotl.Switch;

public sealed class AppletService( SwitchConsole console ) : Service
{
	public override uint Handle( IpcCall call ) => call.Command switch
	{
		0 or 100 or 200 or 201 or 300 or 350 => Open( call, new AppletProxy( console ) ),
		_ => Unsupported( call ),
	};
}

public sealed class AppletProxy( SwitchConsole console ) : Service
{
	public override uint Handle( IpcCall call )
	{
		switch ( call.Command )
		{
			case 0:
				return Open( call, new AppletStateService( console ) );
			case 1:
				return Open( call, new AppletControlService( console ) );
			case 2:
				return Open( call, new AppletWindowService() );
			case 3:
				return Open( call, new AppletAudioService() );
			case 4:
				return Open( call, new AppletDisplayService() );
			case 11:
				return Open( call, new LibraryAppletCreator( console ) );
			case 20:
				return Open( call, new ApplicationFunctions( console ) );
			case 1000:
				return Open( call, new AppletDebugService() );
			default:
				return Unsupported( call );
		}
	}
}

public sealed class AppletStateService( SwitchConsole console ) : Service
{
	private const uint NoMessage = 128 | 3 << 9;
	private const byte GlobalPlatform = 1;

	private readonly KernelEvent _resolutionChanged = new( console.Kernel );

	public override uint Handle( IpcCall call )
	{
		switch ( call.Command )
		{
			case 0:
			case 13:
				return Give( call, console.Messages.Arrived );
			case 1:
				return console.Messages.TryReceive( out uint message ) ? Reply( call, message ) : NoMessage;
			case 5:
				call.Write( (byte)console.PerformanceMode );
				return 0;
			case 6:
				return Reply( call, console.PerformanceMode );
			case 8:
				call.Write( (byte)0 );
				return 0;
			case 62:
				return Reply( call, 0u );
			case 9:
				call.Write( console.Messages.Focus );
				return 0;
			case 10:
			case 11:
			case 12:
			case 20:
			case 51:
			case 52:
			case 53:
			case 54:
			case 59:
			case 66:
			case 900:
				return 0;
			case 50:
			case 55:
				return Reply( call, false );
			case 60:
				call.Write( console.OutputWidth );
				call.Write( console.OutputHeight );
				return 0;
			case 61:
				return Give( call, _resolutionChanged );
			case 91:
				return Reply( call, console.PerformanceConfigurations[console.PerformanceMode] );
			case 300:
				call.Write( GlobalPlatform );
				return 0;
			default:
				return Unsupported( call );
		}
	}
}

public sealed class AppletControlService( SwitchConsole console ) : Service
{
	private readonly KernelEvent _launchable = new( console.Kernel );
	private readonly KernelEvent _suspendedTicksChanged = new( console.Kernel );
	private uint _idleExtension;
	private bool _isAutoSleepDisabled;

	public override uint Handle( IpcCall call )
	{
		switch ( call.Command )
		{
			case 0:
				console.Kernel.Exit();
				return 0;
			case 1:
			case 2:
			case 3:
			case 4:
			case >= 10 and <= 19:
			case 50:
			case 51:
			case 60:
			case 61:
			case 64:
			case 65:
			case 80:
			case 100:
			case 110:
			case 120:
			case 130:
				return 0;
			case 9:
				_launchable.Signal();
				return Give( call, _launchable );
			case 40:
				return Reply( call, console.Display.CreateLayer() );
			case 44:
				call.Write( console.Display.CreateLayer() );
				call.Write( console.Display.CreateLayer() );
				return 0;
			case 62:
				_idleExtension = call.ReadUInt32();
				return 0;
			case 63:
				return Reply( call, _idleExtension );
			case 67:
				return Reply( call, false );
			case 68:
				_isAutoSleepDisabled = call.ReadBool();
				return 0;
			case 69:
				return Reply( call, _isAutoSleepDisabled );
			case 90:
				return Reply( call, 0ul );
			case 91:
				return Give( call, _suspendedTicksChanged );
			default:
				return Unsupported( call );
		}
	}
}

public sealed class AppletWindowService : Service
{
	public const ulong ResourceUser = 1;

	public override uint Handle( IpcCall call ) => call.Command switch
	{
		1 => Reply( call, ResourceUser ),
		10 or 11 or 12 => 0,
		_ => Unsupported( call ),
	};
}

public sealed class AppletAudioService : Service
{
	private float _main = 1f;
	private float _library = 1f;

	public override uint Handle( IpcCall call )
	{
		switch ( call.Command )
		{
			case 0:
				_main = call.ReadSingle();
				_library = call.ReadSingle();
				return 0;
			case 1:
				call.Write( _main );
				return 0;
			case 2:
				call.Write( _library );
				return 0;
			case 3:
			case 4:
				return 0;
			default:
				return Unsupported( call );
		}
	}
}

public sealed class AppletDisplayService : Service
{
	public override uint Handle( IpcCall call ) => call.Command switch
	{
		4 or 8 or 9 or 20 or 28 => 0,
		_ => Unsupported( call ),
	};
}

public sealed class AppletDebugService : Service
{
	public override uint Handle( IpcCall call ) => Unsupported( call );
}
