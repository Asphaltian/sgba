using System.Net;
using System.Threading.Tasks;

namespace Emulotl;

public sealed class Cheat( string name, string code ) : ToggleItem( name )
{
	public string Code { get; } = code;
}

public sealed class CheatList : IToggleList
{
	private const string FileUrl = "https://raw.githubusercontent.com/libretro/libretro-database/master/cht/";
	private const string CacheRoot = "cheats";
	private const string Extension = ".cht";

	private readonly string _activePath;
	private readonly List<string> _masters = [];
	private readonly List<Cheat> _cheats = [];

	public IReadOnlyList<ToggleItem> Items => _cheats;

	private IReadOnlyList<string> ActiveCodes
	{
		get
		{
			string[] codes = [.. _cheats.Where( cheat => cheat.IsOn ).Select( cheat => cheat.Code )];
			return codes.Length == 0 ? codes : [.. _masters, .. codes];
		}
	}

	private CheatList( string text, string activePath, ICheatDevice device )
	{
		_activePath = activePath;
		HashSet<string> active = [.. ReadActive( activePath )];
		string heading = null;
		foreach ( (string name, string code) in Parse( text ) )
		{
			if ( string.IsNullOrWhiteSpace( code ) )
			{
				heading = name;
				continue;
			}

			CheatKind kind = device.Classify( code );
			if ( kind == CheatKind.Master )
				_masters.Add( code );
			if ( kind != CheatKind.Cheat )
				continue;

			if ( heading != null )
				_cheats.Add( new Cheat( heading, null ) { IsHeading = true } );
			heading = null;
			_cheats.Add( new Cheat( name, code ) { IsOn = active.Contains( code ) } );
		}
	}

	public static async Task<CheatList> LoadAsync( GameEntry game, ICheatDevice device )
	{
		string text = await LoadTextAsync( game );
		return text is null ? null : await GameTask.RunInThreadAsync( () => new CheatList( text, ActivePathOf( game ), device ) );
	}

	public static IReadOnlyList<string> ReadActive( GameEntry game ) => ReadActive( ActivePathOf( game ) );

	private static string[] ReadActive( string path ) => FileSystem.Data.FileExists( path )
		? FileSystem.Data.ReadAllText( path ).Split( '\n', StringSplitOptions.RemoveEmptyEntries )
		: [];

	public void Apply( EmulatorComponent emulator )
	{
		FileSystem.Data.CreateDirectory( System.IO.Path.GetDirectoryName( _activePath ) );
		FileSystem.Data.WriteAllText( _activePath, string.Join( '\n', ActiveCodes ) );
		emulator.ApplyCheats( ActiveCodes );
	}

	private static string PathOf( GameEntry game ) => $"{CacheRoot}/{game.SystemId}/{game.NoIntroName}";

	private static string ActivePathOf( GameEntry game ) => $"{PathOf( game )}.txt";

	private static async Task<string> LoadTextAsync( GameEntry game )
	{
		string path = PathOf( game ) + Extension;
		if ( FileSystem.Data.FileExists( path ) )
			return FileSystem.Data.ReadAllText( path );

		string folder = Uri.EscapeDataString( SystemRegistry.ById( game.SystemId ).LibretroPlatform );
		IndexSource source = new( "libretro/libretro-database", $"cht/{folder}", Extension, $"{CacheRoot}/{game.SystemId}/index.txt" );
		LibretroIndex index = await LibretroIndex.GetAsync( source );
		if ( index is null )
			return null;

		if ( index.Find( game, sameRegion: true ) is not { } name )
			return string.Empty;

		using var response = await Http.RequestAsync( $"{FileUrl}{folder}/{Uri.EscapeDataString( name + Extension )}" );
		if ( response.StatusCode == HttpStatusCode.NotFound )
			return string.Empty;

		response.EnsureSuccessStatusCode();
		string text = await response.Content.ReadAsStringAsync();
		FileSystem.Data.WriteAllText( path, text );
		return text;
	}

	private static IEnumerable<(string Name, string Code)> Parse( string text )
	{
		string name = null;
		string code = null;
		foreach ( string line in text.Split( '\n' ) )
		{
			int equals = line.IndexOf( '=' );
			if ( equals < 0 )
				continue;

			string key = line[..equals].TrimEnd();
			string value = line[(equals + 1)..].Trim().Trim( '"' ).Trim();
			if ( key.EndsWith( "_desc" ) )
			{
				if ( name != null )
					yield return (name, code);
				name = WebUtility.HtmlDecode( value );
				code = null;
			}
			else if ( key.EndsWith( "_code" ) )
			{
				code = value;
			}
		}

		if ( name != null )
			yield return (name, code);
	}
}
