namespace Emulotl.Switch;

public sealed class WordFilterService : Service
{
	public override uint Handle( IpcCall call )
	{
		switch ( call.Command )
		{
			case 0:
			case 1:
				return Reply( call, 0u );
			case 2:
				call.WriteBytes( call.Received( 0 ), call.View( call.Sent( 0 ) ) );
				return Reply( call, 0u );
			case 3:
				return 0;
			default:
				return Unsupported( call );
		}
	}
}

public sealed class TextFilterService : Service
{
	public override uint Handle( IpcCall call )
	{
		switch ( call.Command )
		{
			case 0:
				return Reply( call, false );
			case 1:
				call.WriteBytes( call.Received( 0 ), call.View( call.Sent( 0 ) ) );
				return 0;
			default:
				return Unsupported( call );
		}
	}
}
