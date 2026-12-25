namespace Emulotl.Switch;

public sealed class FriendServiceFactory( Kernel kernel ) : Service
{
	public override uint Handle( IpcCall call ) => call.Command switch
	{
		0 => Open( call, new FriendService( kernel ) ),
		1 => Open( call, new FriendNotifications( kernel ) ),
		2 => Open( call, new FriendSuspension() ),
		_ => Unsupported( call ),
	};
}

public sealed class FriendService( Kernel kernel ) : Service
{
	private const uint InternetRequestDenied = 121 | 6 << 9;
	private const int RegistrationKeySize = 0x40;

	private readonly KernelEvent _completed = new( kernel );

	public override uint Handle( IpcCall call )
	{
		switch ( call.Command )
		{
			case 0:
				return Give( call, _completed );
			case 1:
			case 10102:
			case 10121:
			case 10421:
			case 10600:
			case 10601:
			case 10610:
			case 10702:
			case 20104:
				return 0;
			case 10100:
			case 10101:
			case 10400:
			case 20100:
			case 20101:
			case 20201:
			case 20300:
				return Reply( call, 0u );
			case 10120:
			case 10420:
				return Reply( call, true );
			case 10110:
			case 10200:
			case 10211:
			case 10500:
			case 20103:
				return InternetRequestDenied;
			case 10700:
			case 10701:
				call.WriteBytes( call.Received( 0 ), stackalloc byte[RegistrationKeySize] );
				return 0;
			case 20200:
				return Reply( call, 0ul );
			default:
				return Unsupported( call );
		}
	}
}

public sealed class FriendNotifications( Kernel kernel ) : Service
{
	private const uint QueueEmpty = 121 | 15 << 9;

	private readonly KernelEvent _arrived = new( kernel );

	public override uint Handle( IpcCall call ) => call.Command switch
	{
		0 => Give( call, _arrived ),
		1 => 0,
		2 => QueueEmpty,
		_ => Unsupported( call ),
	};
}

public sealed class FriendSuspension : Service
{
	public override uint Handle( IpcCall call ) => Unsupported( call );
}
