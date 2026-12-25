namespace Emulotl.Switch;

public sealed class LibraryAppletCreator( SwitchConsole console ) : Service
{
	public override uint Handle( IpcCall call )
	{
		switch ( call.Command )
		{
			case 0:
				return Open( call, new LibraryAppletAccessor( console, call.ReadUInt32() ) );
			case 1:
				return 0;
			case 2:
				return Reply( call, false );
			case 10:
				return Open( call, new AppletStorage( new byte[call.ReadUInt64()] ) );
			case 11:
				call.ReadUInt32();
				if ( call.GetHandle<TransferMemory>( 0 ) is not { } transfer )
					return KernelResult.InvalidHandle;
				return Open( call, new AppletStorage( call.ReadBytes( new IpcBuffer( transfer.Address, transfer.Size ) ) ) );
			default:
				return Unsupported( call );
		}
	}
}
