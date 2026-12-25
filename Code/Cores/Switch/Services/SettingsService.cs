using System.Buffers.Binary;
using System.Text;

namespace Emulotl.Switch;

public sealed class SettingsService : Service
{
	private const uint InvalidLanguage = 105 | 625 << 9;
	private const int AmericaRegion = 1;
	private const int EnglishIndex = 1;

	[SkipHotload]
	private static string[] _languages =
	[
		"ja", "en-US", "fr", "de", "it", "es", "zh-CN", "ko", "nl", "pt", "ru", "zh-TW", "en-GB", "fr-CA", "es-419", "zh-Hans", "zh-Hant", "pt-BR",
	];

	public static ulong Language => Encode( _languages[EnglishIndex] );

	public override uint Handle( IpcCall call )
	{
		switch ( call.Command )
		{
			case 0:
				return Reply( call, Language );
			case 1:
			case 5:
				return Reply( call, WriteLanguages( call ) );
			case 2:
				uint index = call.ReadUInt32();
				return index < _languages.Length ? Reply( call, Encode( _languages[index] ) ) : InvalidLanguage;
			case 3:
			case 6:
				return Reply( call, (uint)_languages.Length );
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
		int count = (int)Math.Min( buffer.Size / 8, (ulong)_languages.Length );
		for ( int i = 0; i < count; i++ )
			call.Memory.Write64( buffer.Address + (ulong)i * 8, Encode( _languages[i] ) );
		return (uint)count;
	}

	private static ulong Encode( string language )
	{
		Span<byte> code = stackalloc byte[8];
		code.Clear();
		Encoding.ASCII.GetBytes( language, code );
		return BinaryPrimitives.ReadUInt64LittleEndian( code );
	}
}
