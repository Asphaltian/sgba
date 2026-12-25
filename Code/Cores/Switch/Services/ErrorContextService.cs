namespace Emulotl.Switch;

public sealed class ErrorContextService : Service
{
	public override uint Handle( IpcCall call ) => call.Command switch
	{
		0 => Open( call, new ErrorContextRegistrar() ),
		_ => Unsupported( call ),
	};
}

public sealed class ErrorContextRegistrar : Service
{
	public override uint Handle( IpcCall call ) => call.Command switch
	{
		0 => Reply( call, 0u ),
		_ => Unsupported( call ),
	};
}
