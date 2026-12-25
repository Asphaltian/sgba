namespace Emulotl.Switch;

public sealed class ParentalControlFactory : Service
{
	public override uint Handle( IpcCall call ) => call.Command is 0 or 1 ? Open( call, new ParentalControlService() ) : Unsupported( call );
}

public sealed class ParentalControlService : Service
{
	public override uint Handle( IpcCall call ) => call.Command switch
	{
		1 or 1001 or 1013 or 1017 or 1018 or 1061 or 1063 or 1064 => 0,
		1031 or 1062 => Reply( call, false ),
		1065 => Reply( call, true ),
		_ => Unsupported( call ),
	};
}
