namespace Emulotl.Switch;

public sealed class SettingsService( SwitchConsole console ) : Service
{
	private const uint InvalidLanguage = 105 | 625 << 9;
	private const int AmericaRegion = 1;

	public override uint Handle( IpcCall call )
	{
		switch ( call.Command )
		{
			case 0:
				return Reply( call, console.Language.Code );
			case 1:
			case 5:
				return Reply( call, WriteLanguages( call ) );
			case 2:
				uint index = call.ReadUInt32();
				return index < SystemLanguage.Codes.Length ? Reply( call, SystemLanguage.Codes[index] ) : InvalidLanguage;
			case 3:
			case 6:
				return Reply( call, (uint)SystemLanguage.Codes.Length );
			case 4:
				return Reply( call, (uint)AmericaRegion );
			case 8:
				return Reply( call, false );
			default:
				return Unsupported( call );
		}
	}

	private static uint WriteLanguages( IpcCall call )
	{
		IpcBuffer buffer = call.Received( 0 );
		int count = (int)Math.Min( buffer.Size / 8, (ulong)SystemLanguage.Codes.Length );
		for ( int i = 0; i < count; i++ )
			call.Memory.Write64( buffer.Address + (ulong)i * 8, SystemLanguage.Codes[i] );
		return (uint)count;
	}
}
