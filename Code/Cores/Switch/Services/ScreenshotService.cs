namespace Emulotl.Switch;

public sealed class ScreenshotService : Service
{
	private const int AlbumEntrySize = 0x20;

	public override uint Handle( IpcCall call )
	{
		switch ( call.Command )
		{
			case 32:
				return 0;
			case 203:
			case 205:
			case 210:
				call.Write( stackalloc byte[AlbumEntrySize], 8 );
				return 0;
			default:
				return Unsupported( call );
		}
	}
}
