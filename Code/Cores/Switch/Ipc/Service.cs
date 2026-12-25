namespace Emulotl.Switch;

public abstract class Service
{
	private const uint UnknownCommand = 10 | 221 << 9;

	public abstract uint Handle( IpcCall call );

	public virtual void OnClosed() { }

	protected uint Unsupported( IpcCall call )
	{
		EmuLog.Write( LogCategory.Core, LogLevel.Stub, $"{GetType().Name} has no command {call.Command}" );
		return UnknownCommand;
	}

	protected static uint Open( IpcCall call, Service service )
	{
		call.Return( service );
		return 0;
	}

	protected static uint Give( IpcCall call, KernelObject value )
	{
		call.ReturnCopy( value );
		return 0;
	}

	protected static uint Reply( IpcCall call, uint value )
	{
		call.Write( value );
		return 0;
	}

	protected static uint Reply( IpcCall call, ulong value )
	{
		call.Write( value );
		return 0;
	}

	protected static uint Reply( IpcCall call, bool value )
	{
		call.Write( value );
		return 0;
	}
}
