using System.Buffers.Binary;
using System.Numerics;
using System.Text;

namespace Emulotl.Switch;

public sealed class SystemLanguage( string name, int title )
{
	public static SystemLanguage English => _titles[0];

	[SkipHotload]
	private static SystemLanguage[] _titles =
	[
		new( "en-US", 0 ), new( "en-GB", 1 ), new( "ja", 2 ), new( "fr", 3 ), new( "de", 4 ), new( "es-419", 5 ),
		new( "es", 6 ), new( "it", 7 ), new( "nl", 8 ), new( "fr-CA", 9 ), new( "pt", 10 ), new( "ru", 11 ),
		new( "ko", 12 ), new( "zh-Hant", 13 ), new( "zh-Hans", 14 ), new( "pt-BR", 15 ), new( "pl", 16 ), new( "th", 17 ),
	];

	[SkipHotload]
	public static ulong[] Codes { get; private set; } = [.. new[]
	{
		"ja", "en-US", "fr", "de", "it", "es", "zh-CN", "ko", "nl", "pt", "ru", "zh-TW", "en-GB", "fr-CA", "es-419", "zh-Hans", "zh-Hant", "pt-BR", "pl", "th",
	}.Select( Encode )];

	public ulong Code { get; } = Encode( name );

	public static SystemLanguage Find( string language )
	{
		string name = language switch
		{
			"zh-cn" => "zh-Hans",
			"zh-tw" => "zh-Hant",
			_ => language
		};
		return _titles.FirstOrDefault( entry => entry.Matches( name ) ) ?? English;
	}

	public SystemLanguage ChooseFrom( uint supportedTitles )
	{
		if ( supportedTitles == 0 || (supportedTitles >> title & 1) != 0 )
			return this;

		int first = BitOperations.TrailingZeroCount( supportedTitles );
		return first < _titles.Length ? _titles[first] : this;
	}

	private bool Matches( string language ) => name.Equals( language, StringComparison.OrdinalIgnoreCase );

	private static ulong Encode( string language )
	{
		Span<byte> code = stackalloc byte[8];
		code.Clear();
		Encoding.ASCII.GetBytes( language, code );
		return BinaryPrimitives.ReadUInt64LittleEndian( code );
	}
}
