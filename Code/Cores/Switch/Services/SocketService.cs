namespace Emulotl.Switch;

public sealed class SocketService : Service
{
	private const int NetworkDown = 100;

	public override uint Handle( IpcCall call )
	{
		switch ( call.Command )
		{
			case 0:
				return Reply( call, 0u );
			case 1:
				return 0;
			case >= 2 and <= 31:
				call.Write( -1 );
				call.Write( NetworkDown );
				return 0;
			default:
				return Unsupported( call );
		}
	}
}

public sealed class NameResolverService : Service
{
	private const uint TryAgain = 2;

	private uint _cancelHandle;

	public override uint Handle( IpcCall call )
	{
		switch ( call.Command )
		{
			case 2:
			case 3:
			case 6:
				call.Write( TryAgain );
				call.Write( TryAgain );
				call.Write( 0u );
				return 0;
			case 8:
				return Reply( call, ++_cancelHandle );
			case 9:
			case 14:
				return 0;
			case 10:
			case 11:
			case 12:
				call.Write( 0u );
				call.Write( TryAgain );
				call.Write( TryAgain );
				return 0;
			default:
				return Unsupported( call );
		}
	}
}

public sealed class ServerNameService : Service
{
	private const int NameSize = 0x100;
	private const int EnvironmentSize = 8;

	private static ReadOnlySpan<byte> Environment => "lp1"u8;

	public override uint Handle( IpcCall call )
	{
		switch ( call.Command )
		{
			case 10:
				WriteText( call, NameSize );
				return 0;
			case 11:
				WriteText( call, EnvironmentSize );
				return 0;
			case 20:
				call.WriteBytes( call.Received( 0 ), call.View( call.Sent( 0 ) ) );
				return 0;
			case 21:
				call.WriteBytes( call.Received( 0 ), call.View( call.Sent( 0 ) ) );
				return Reply( call, 0u );
			default:
				return Unsupported( call );
		}
	}

	private static void WriteText( IpcCall call, int size )
	{
		Span<byte> text = stackalloc byte[size];
		text.Clear();
		Environment.CopyTo( text );
		call.WriteBytes( call.Received( 0 ), text );
	}
}
