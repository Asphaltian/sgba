namespace Emulotl.Switch;

public sealed class NetworkInterfaceFactory( Kernel kernel ) : Service
{
	public override uint Handle( IpcCall call ) => call.Command is 4 or 5 ? Open( call, new NetworkInterfaceService( kernel ) ) : Unsupported( call );
}

public sealed class NetworkInterfaceService( Kernel kernel ) : Service
{
	private const uint NoConnection = 110 | 300 << 9;
	private const int ClientIdSize = 4;

	public override uint Handle( IpcCall call )
	{
		switch ( call.Command )
		{
			case 1:
				call.WriteBytes( call.Received( 0 ), stackalloc byte[ClientIdSize] );
				return 0;
			case 4:
				return Open( call, new NetworkRequest( kernel ) );
			case 5:
			case 12:
			case 15:
			case 18:
				return NoConnection;
			case 21:
				return Reply( call, false );
			default:
				return Unsupported( call );
		}
	}
}

public sealed class NetworkRequest( Kernel kernel ) : Service
{
	private const uint Failed = 1;
	private const uint NotAvailable = 110 | 112 << 9;
	private const uint NoApplet = 110 | 180 << 9;

	private readonly KernelEvent _stateChanged = new( kernel );
	private readonly KernelEvent _other = new( kernel );

	public override uint Handle( IpcCall call )
	{
		switch ( call.Command )
		{
			case 0:
				return Reply( call, Failed );
			case 1:
				return NotAvailable;
			case 2:
				call.ReturnCopy( _stateChanged );
				call.ReturnCopy( _other );
				return 0;
			case 4:
				_stateChanged.Signal();
				return 0;
			case 3:
			case >= 5 and <= 11:
				return 0;
			case 21:
				return NoApplet;
			default:
				return Unsupported( call );
		}
	}
}
