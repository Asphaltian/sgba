namespace Emulotl.Switch;

public sealed class NearFieldFactory( Kernel kernel ) : Service
{
	public override uint Handle( IpcCall call ) => call.Command == 0 ? Open( call, new NearFieldService( kernel ) ) : Unsupported( call );
}

public sealed class NearFieldService( Kernel kernel ) : Service
{
	private const uint DeviceNotFound = 115 | 64 << 9;

	private readonly KernelEvent _availabilityChanged = new( kernel );
	private bool _isInitialized;

	public override uint Handle( IpcCall call )
	{
		switch ( call.Command )
		{
			case 0:
			case 400:
				_isInitialized = true;
				return 0;
			case 1:
			case 401:
				_isInitialized = false;
				return 0;
			case >= 2 and <= 18:
			case 20:
			case 21:
			case 24:
				return DeviceNotFound;
			case 19:
			case 402:
				return Reply( call, _isInitialized ? 1u : 0u );
			case 23:
				return Give( call, _availabilityChanged );
			case 403:
				return Reply( call, false );
			default:
				return Unsupported( call );
		}
	}
}
