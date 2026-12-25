namespace Emulotl.Switch;

public sealed class BatteryService( SwitchConsole console ) : Service
{
	public override uint Handle( IpcCall call )
	{
		switch ( call.Command )
		{
			case 0:
				return Reply( call, 100u );
			case 1:
				return Reply( call, 1u );
			case 7:
				return Open( call, new BatterySession( console.Kernel ) );
			case 13:
			case 15:
				call.Write( 100.0 );
				return 0;
			case 14:
				return Reply( call, true );
			default:
				return Unsupported( call );
		}
	}
}

public sealed class BatterySession( Kernel kernel ) : Service
{
	private readonly KernelEvent _changed = new( kernel );

	public override uint Handle( IpcCall call ) => call.Command switch
	{
		0 => Give( call, _changed ),
		1 or 2 or 3 or 4 => 0,
		_ => Unsupported( call ),
	};
}
