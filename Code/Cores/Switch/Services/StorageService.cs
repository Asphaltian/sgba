namespace Emulotl.Switch;

public sealed class StorageService( StorageReader reader, IFileContent file ) : Service
{
	public override uint Handle( IpcCall call )
	{
		switch ( call.Command )
		{
			case 0:
				return Read( call );
			case 4:
				call.Write( file.Length );
				return 0;
			default:
				return Unsupported( call );
		}
	}

	private uint Read( IpcCall call )
	{
		long offset = call.ReadInt64();
		if ( offset < 0 || offset > file.Length )
			return FileResult.OutOfRange;

		IpcBuffer buffer = call.Received( 0 );
		return reader.Read( call, file, offset, buffer.Address, Math.Min( call.ReadUInt64(), buffer.Size ) );
	}
}
