namespace Emulotl.Switch;

public sealed class BluetoothService( Kernel kernel ) : Service
{
	private readonly KernelEvent _received = new( kernel );

	public override uint Handle( IpcCall call ) => call.Command == 9 ? Give( call, _received ) : Unsupported( call );
}

public sealed class BluetoothManagerFactory( Kernel kernel ) : Service
{
	public override uint Handle( IpcCall call ) => call.Command == 0 ? Open( call, new BluetoothManager( kernel ) ) : Unsupported( call );
}

public sealed class BluetoothManager( Kernel kernel ) : Service
{
	private readonly KernelEvent _scanned = new( kernel );
	private readonly KernelEvent _connected = new( kernel );
	private readonly KernelEvent _servicesFound = new( kernel );
	private readonly KernelEvent _packetSizeChanged = new( kernel );

	public override uint Handle( IpcCall call )
	{
		switch ( call.Command )
		{
			case 0:
				return Acquire( call, _scanned );
			case 17:
				return Acquire( call, _connected );
			case 26:
				return Acquire( call, _servicesFound );
			case 33:
				return Acquire( call, _packetSizeChanged );
			default:
				return Unsupported( call );
		}
	}

	private static uint Acquire( IpcCall call, KernelEvent value )
	{
		call.ReturnCopy( value );
		return Reply( call, true );
	}
}
