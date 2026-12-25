namespace Emulotl.Switch;

public sealed class FatalService( SwitchConsole console ) : Service
{
	public override uint Handle( IpcCall call )
	{
		switch ( call.Command )
		{
			case 0:
			case 1:
			case 2:
				EmuLog.Write( LogCategory.Core, LogLevel.Error, $"The program stopped with error 0x{call.ReadUInt32():X}" );
				console.Kernel.Exit();
				return 0;
			default:
				return Unsupported( call );
		}
	}
}
