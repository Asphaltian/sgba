namespace Emulotl.Switch;

public sealed class PerformanceService( SwitchConsole console ) : Service
{
	public override uint Handle( IpcCall call )
	{
		switch ( call.Command )
		{
			case 0:
				return Open( call, new PerformanceSession( console.PerformanceConfigurations ) );
			case 1:
				return Reply( call, console.PerformanceMode );
			case 6:
				return Reply( call, false );
			default:
				return Unsupported( call );
		}
	}
}

public sealed class PerformanceSession( uint[] configurations ) : Service
{
	public override uint Handle( IpcCall call )
	{
		switch ( call.Command )
		{
			case 0:
				uint mode = call.ReadUInt32();
				uint configuration = call.ReadUInt32();
				if ( mode < configurations.Length )
					configurations[mode] = configuration;
				return 0;
			case 1:
				return Reply( call, configurations[call.ReadUInt32() & 1] );
			case 2:
				return 0;
			default:
				return Unsupported( call );
		}
	}
}
