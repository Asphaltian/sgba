using System.Text;

namespace Emulotl.Switch;

public sealed class SystemSettingsService : Service
{
	private const int VersionSize = 0x100;
	private const uint ItemNotFound = 105 | 11 << 9;

	public override uint Handle( IpcCall call )
	{
		switch ( call.Command )
		{
			case 3:
			case 4:
				call.WriteBytes( call.Received( 0 ), Version() );
				return 0;
			case 23:
				return Reply( call, 0u );
			case 37:
			case 38:
				return ItemNotFound;
			case 62:
				return Reply( call, false );
			case 77:
				call.WriteBytes( call.Received( 0 ), Encoding.UTF8.GetBytes( "Nintendo Switch\0" ) );
				return 0;
			default:
				return Unsupported( call );
		}
	}

	private static byte[] Version()
	{
		byte[] version = new byte[VersionSize];
		version[0] = (byte)(HomebrewLoader.SystemVersion >> 16 & 0xFF);
		version[1] = (byte)(HomebrewLoader.SystemVersion >> 8 & 0xFF);
		version[2] = (byte)(HomebrewLoader.SystemVersion & 0xFF);
		string number = $"{version[0]}.{version[1]}.{version[2]}";
		Encoding.ASCII.GetBytes( "NX", version.AsSpan( 0x08 ) );
		Encoding.ASCII.GetBytes( number, version.AsSpan( 0x68 ) );
		Encoding.ASCII.GetBytes( $"NintendoSDK Firmware for NX {number}-1.0", version.AsSpan( 0x80 ) );
		return version;
	}
}
