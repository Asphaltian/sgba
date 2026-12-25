using System.Net;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Emulotl;

public sealed record GameInfo(
	string Name,
	string Region,
	string Serial,
	string Developer,
	string Publisher,
	string ReleaseYear,
	string ReleaseMonth,
	string Genre,
	string Franchise,
	string EsrbRating,
	string MaxUsers
);

internal static class LibretroDb
{
	private const string BaseUrl = "https://raw.githubusercontent.com/libretro/libretro-database/master/metadat/";
	private const string CacheDirectory = "database/metadat";
	private const string NoIntro = "no-intro";

	private sealed record Release( string Name, string Region, string Serial, string Value );

	private sealed class Dat
	{
		private readonly Dictionary<string, Release> _byCrc = new( StringComparer.OrdinalIgnoreCase );
		private readonly Dictionary<string, Release> _byTitle = [];

		public void Add( string crc, Release release )
		{
			if ( crc.Length > 0 )
				_byCrc[crc] = release;

			_byTitle.TryAdd( NormalizeTitle( release.Name ), release );
		}

		public bool Contains( string crc ) => _byCrc.ContainsKey( crc );

		public Release Find( string crc, params ReadOnlySpan<string> titles )
		{
			if ( !string.IsNullOrEmpty( crc ) && _byCrc.TryGetValue( crc, out Release release ) )
				return release;

			foreach ( string title in titles )
			{
				if ( !string.IsNullOrEmpty( title ) && _byTitle.TryGetValue( NormalizeTitle( title ), out release ) )
					return release;
			}

			return null;
		}
	}

	[SkipHotload]
	private static Dictionary<string, Task<Dat>> _dats = [];

	public static async Task<GameInfo> FetchAsync( GameEntry game, GameHashes hashes )
	{
		string platform = SystemRegistry.ById( game.SystemId ).LibretroPlatform;
		if ( platform == null )
			return new GameInfo( null, null, null, game.Assets?.Author, null, null, null, null, null, null, null );

		string crc = hashes?.Crc;

		Dat noIntro = await GetDatAsync( platform, NoIntro, null );
		Release known = noIntro?.Find( crc, game.NoIntroName, game.DisplayTitle );

		Task<string> developer = GetValueAsync( platform, "developer", "developer", game, known, crc );
		Task<string> publisher = GetValueAsync( platform, "publisher", "publisher", game, known, crc );
		Task<string> releaseYear = GetValueAsync( platform, "releaseyear", "releaseyear", game, known, crc );
		Task<string> releaseMonth = GetValueAsync( platform, "releasemonth", "releasemonth", game, known, crc );
		Task<string> genre = GetValueAsync( platform, "genre", "genre", game, known, crc );
		Task<string> franchise = GetValueAsync( platform, "franchise", "franchise", game, known, crc );
		Task<string> esrbRating = GetValueAsync( platform, "esrb", "esrb_rating", game, known, crc );
		Task<string> maxUsers = GetValueAsync( platform, "maxusers", "users", game, known, crc );

		return new GameInfo(
			known?.Name,
			known?.Region,
			known?.Serial,
			await developer,
			await publisher,
			await releaseYear,
			await releaseMonth,
			await genre,
			await franchise,
			await esrbRating,
			await maxUsers );
	}

	public static async Task<bool> IsOriginalAsync( GameEntry game, GameHashes hashes )
	{
		if ( SystemRegistry.ById( game.SystemId ).LibretroPlatform is not { } platform )
			return true;

		Dat noIntro = await GetDatAsync( platform, NoIntro, null );
		return noIntro is null || noIntro.Contains( hashes.Crc );
	}

	private static async Task<string> GetValueAsync( string platform, string folder, string property, GameEntry game, Release known, string crc )
	{
		Dat dat = await GetDatAsync( platform, folder, property );
		return dat?.Find( crc, known?.Name, game.NoIntroName, game.DisplayTitle )?.Value;
	}

	private static async Task<Dat> GetDatAsync( string platform, string folder, string property )
	{
		string key = $"{folder}/{platform}.dat";
		if ( !_dats.TryGetValue( key, out Task<Dat> task ) )
			_dats[key] = task = LoadDatAsync( platform, folder, property );

		try
		{
			return await task;
		}
		catch ( Exception ex )
		{
			if ( _dats.Remove( key ) )
				Log.Warning( $"[Emulotl] Game information {key} failed: {ex.Message}" );
			return null;
		}
	}

	private static async Task<Dat> LoadDatAsync( string platform, string folder, string property )
	{
		string cachePath = $"{CacheDirectory}/{folder}/{platform}.dat";
		string text;

		if ( FileSystem.Data.FileExists( cachePath ) )
		{
			text = FileSystem.Data.ReadAllText( cachePath );
		}
		else
		{
			using var response = await Http.RequestAsync( $"{BaseUrl}{folder}/{Uri.EscapeDataString( platform )}.dat" );
			if ( response.StatusCode == HttpStatusCode.NotFound )
				return new Dat();

			response.EnsureSuccessStatusCode();
			text = await response.Content.ReadAsStringAsync();
			FileSystem.Data.CreateDirectory( $"{CacheDirectory}/{folder}" );
			FileSystem.Data.WriteAllText( cachePath, text );
		}

		return await GameTask.RunInThreadAsync( () => Parse( text, property ) );
	}

	private static Dat Parse( string text, string property )
	{
		var dat = new Dat();
		foreach ( string block in EnumerateGameBlocks( text ) )
		{
			string name = ReadValue( block, "comment" );
			if ( name.Length == 0 )
				name = ReadValue( block, "name" );

			string value = property == null ? string.Empty : ReadValue( block, property );
			if ( name.Length == 0 || (property != null && value.Length == 0) )
				continue;

			dat.Add( ReadValue( block, "crc" ), new Release( name, ReadValue( block, "region" ), ReadValue( block, "serial" ), value ) );
		}
		return dat;
	}

	private static IEnumerable<string> EnumerateGameBlocks( string text )
	{
		int cursor = 0;
		while ( true )
		{
			int start = text.IndexOf( "game (", cursor, StringComparison.Ordinal );
			if ( start < 0 )
				yield break;

			int open = start + "game (".Length;
			int end = FindBlockEnd( text, open );
			if ( end < 0 )
				yield break;

			yield return text[open..end];
			cursor = end + 1;
		}
	}

	private static int FindBlockEnd( string text, int position )
	{
		int depth = 1;
		bool quoted = false;
		for ( ; position < text.Length; position++ )
		{
			char ch = text[position];
			if ( ch == '"' )
				quoted = !quoted;
			else if ( !quoted && ch == '(' )
				depth++;
			else if ( !quoted && ch == ')' && --depth == 0 )
				return position;
		}
		return -1;
	}

	private static string ReadValue( string block, string property )
	{
		Match match = Regex.Match( block, $"\\b{property}\\s+(?:\"([^\"]*)\"|([^\\s\")]+))" );
		return match.Success ? (match.Groups[1].Value + match.Groups[2].Value).Trim() : string.Empty;
	}

	private static string NormalizeTitle( string value ) => Regex.Replace( value.Trim().ToLowerInvariant(), "\\s+", " " );
}
