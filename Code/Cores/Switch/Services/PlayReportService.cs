namespace Emulotl.Switch;

public sealed class PlayReportService( SwitchConsole console ) : Service
{
	public override uint Handle( IpcCall call ) => call.Command switch
	{
		(>= 10100 and <= 10107) or 10200 => 0,
		10300 => Reply( call, 0u ),
		10400 => Reply( call, console.Kernel.Entropy( 0 ) ),
		_ => Unsupported( call ),
	};
}
