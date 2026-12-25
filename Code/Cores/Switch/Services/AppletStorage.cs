namespace Emulotl.Switch;

public sealed class AppletStorage( byte[] data ) : Service
{
	public byte[] Data => data;

	public override uint Handle( IpcCall call ) => call.Command switch
	{
		0 => Open( call, new AppletStorageAccessor( data ) ),
		_ => Unsupported( call ),
	};
}

public sealed class AppletStorageAccessor( byte[] data ) : Service
{
	private const uint OutOfBounds = 128 | 503 << 9;

	public override uint Handle( IpcCall call )
	{
		switch ( call.Command )
		{
			case 0:
				return Reply( call, (ulong)data.Length );
			case 10:
				return Copy( call, call.Sent( 0 ), true );
			case 11:
				return Copy( call, call.Received( 0 ), false );
			default:
				return Unsupported( call );
		}
	}

	private uint Copy( IpcCall call, IpcBuffer buffer, bool isWrite )
	{
		ulong offset = call.ReadUInt64();
		if ( offset > (ulong)data.Length || buffer.Size > (ulong)data.Length - offset )
			return OutOfBounds;

		Span<byte> range = data.AsSpan( (int)offset, (int)buffer.Size );
		if ( isWrite )
			call.Memory.Read( buffer.Address, range );
		else
			call.Memory.Write( buffer.Address, range );
		return 0;
	}
}
