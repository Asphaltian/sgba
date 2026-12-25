using System.Text;

namespace Emulotl.Switch;

public sealed class ServiceManager( SwitchConsole console ) : Service
{
	private const uint InvalidClient = 21 | 2 << 9;
	private const uint NotRegistered = 21 | 7 << 9;
	private const int NameLength = 8;

	private bool _isRegistered;

	public override uint Handle( IpcCall call )
	{
		switch ( call.Command )
		{
			case 0:
				_isRegistered = true;
				return 0;
			case 1:
				if ( !_isRegistered )
					return InvalidClient;

				ReadOnlySpan<byte> name = call.ReadData( NameLength, 1 );
				int length = name.IndexOf( (byte)0 );
				string text = Encoding.ASCII.GetString( length < 0 ? name : name[..length] );
				if ( console.Connect( text ) is not { } service )
				{
					EmuLog.Write( LogCategory.Core, LogLevel.Stub, $"Service {text} is not available" );
					return NotRegistered;
				}

				return Open( call, service );
			case 4:
				_isRegistered = false;
				return 0;
			default:
				return Unsupported( call );
		}
	}
}
