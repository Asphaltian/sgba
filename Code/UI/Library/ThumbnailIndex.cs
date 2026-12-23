using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Emulotl;

internal sealed class ThumbnailIndex
{
	private const string TreeUrl = "https://api.github.com/repos/libretro-thumbnails/";
	private const string CacheRoot = "thumbnails/index";
	private const string ImageExtension = ".png";
	private const int CacheDays = 14;
	private const int RetrySeconds = 300;

	private static Dictionary<string, Task<ThumbnailIndex>> _tasks = [];
	private static Dictionary<string, RealTimeUntil> _retryAt = [];

	private readonly Dictionary<string, string> _byName = [];
	private readonly Dictionary<string, List<string>> _byTitle = [];

	public bool FromCache { get; }

	private ThumbnailIndex( IEnumerable<string> names, bool fromCache )
	{
		FromCache = fromCache;

		foreach ( string name in names )
		{
			_byName.TryAdd( Normalize( name ), name );

			string title = Normalize( StripTags( name ) );
			if ( !_byTitle.TryGetValue( title, out var releases ) )
				_byTitle[title] = releases = [];
			releases.Add( name );
		}
	}

	public string Find( GameEntry game )
	{
		if ( _byName.TryGetValue( Normalize( game.NoIntroName ), out string exact ) )
			return exact;

		if ( !_byTitle.TryGetValue( Normalize( game.DisplayTitle ), out var releases ) )
			return null;

		return releases.MinBy( name => Score( name, game.Region ) );
	}

	public static Task<ThumbnailIndex> GetAsync( string platform, string directory )
	{
		string key = $"{platform}/{directory}";
		if ( _tasks.TryGetValue( key, out var task ) )
			return task;

		if ( _retryAt.TryGetValue( key, out RealTimeUntil retry ) && !retry )
			return Task.FromResult<ThumbnailIndex>( null );

		return Load( key, platform, directory, refresh: false );
	}

	public static Task<ThumbnailIndex> RefreshAsync( string platform, string directory, ThumbnailIndex outdated )
	{
		string key = $"{platform}/{directory}";
		if ( _tasks.TryGetValue( key, out var task ) && (!task.IsCompletedSuccessfully || task.Result != outdated) )
			return task;

		if ( _retryAt.TryGetValue( key, out RealTimeUntil retry ) && !retry )
			return Task.FromResult( outdated );

		return Load( key, platform, directory, refresh: true );
	}

	private static Task<ThumbnailIndex> Load( string key, string platform, string directory, bool refresh )
	{
		var task = LoadAsync( key, platform, directory, refresh );
		if ( !task.IsCompleted )
			_tasks[key] = task;
		return task;
	}

	private static async Task<ThumbnailIndex> LoadAsync( string key, string platform, string directory, bool refresh )
	{
		string cachePath = $"{CacheRoot}/{platform}/{directory}.txt";
		string[] cached = ReadCache( cachePath, out bool stale );
		bool fromCache = true;

		if ( cached == null || stale || refresh )
		{
			try
			{
				string[] names = await RequestNamesAsync( platform, directory );
				FileSystem.Data.CreateDirectory( $"{CacheRoot}/{platform}" );
				FileSystem.Data.WriteAllText( cachePath, $"{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}\n{string.Join( '\n', names )}" );
				cached = names;
				fromCache = false;
			}
			catch ( Exception ex )
			{
				Log.Warning( $"[Emulotl] {directory} listing for {platform} failed: {ex.Message}" );
				_retryAt[key] = RetrySeconds;
			}
		}

		if ( cached == null )
		{
			_tasks.Remove( key );
			return null;
		}

		var index = new ThumbnailIndex( cached, fromCache );
		_tasks[key] = Task.FromResult( index );
		return index;
	}

	private static string[] ReadCache( string path, out bool stale )
	{
		stale = false;
		if ( !FileSystem.Data.FileExists( path ) )
			return null;

		string[] lines = FileSystem.Data.ReadAllText( path ).Split( '\n', StringSplitOptions.RemoveEmptyEntries );
		if ( lines.Length == 0 || !long.TryParse( lines[0], out long written ) )
			return null;

		stale = DateTimeOffset.UtcNow - DateTimeOffset.FromUnixTimeSeconds( written ) > TimeSpan.FromDays( CacheDays );
		return lines[1..];
	}

	private static async Task<string[]> RequestNamesAsync( string platform, string directory )
	{
		using var response = await Http.RequestAsync( $"{TreeUrl}{Thumbnails.RepositoryOf( platform )}/git/trees/master:{directory}" );
		if ( response.StatusCode == HttpStatusCode.NotFound )
			return [];

		response.EnsureSuccessStatusCode();
		byte[] body = await response.Content.ReadAsByteArrayAsync();
		return await GameTask.RunInThreadAsync( () => ParseTree( body ) );
	}

	private static string[] ParseTree( byte[] body )
	{
		using var document = JsonDocument.Parse( body );
		var names = new List<string>();
		foreach ( JsonElement entry in document.RootElement.GetProperty( "tree" ).EnumerateArray() )
		{
			string path = entry.GetProperty( "path" ).GetString();
			if ( path.EndsWith( ImageExtension, StringComparison.OrdinalIgnoreCase ) )
				names.Add( path[..^ImageExtension.Length] );
		}
		return [.. names];
	}

	private static string Normalize( string value )
	{
		var builder = new StringBuilder( value.Length );
		bool pendingSpace = false;

		foreach ( char ch in value )
		{
			if ( char.IsWhiteSpace( ch ) || ch is '_' or '&' or '*' or '/' or ':' or '`' or '<' or '>' or '?' or '\\' or '|' or '"' )
			{
				pendingSpace = builder.Length > 0;
				continue;
			}

			if ( pendingSpace )
			{
				builder.Append( ' ' );
				pendingSpace = false;
			}

			builder.Append( char.ToLowerInvariant( ch ) );
		}

		return builder.ToString();
	}

	private static string StripTags( string name )
	{
		return Regex.Replace( name, "\\s*\\([^)]*\\)", string.Empty ).Trim();
	}

	private static int Score( string name, string region )
	{
		int score = 0;

		if ( !string.IsNullOrWhiteSpace( region ) && name.Contains( $"({region})", StringComparison.OrdinalIgnoreCase ) ) score -= 30;
		if ( name.Contains( "(USA", StringComparison.OrdinalIgnoreCase ) ) score -= 20;
		if ( name.Contains( "(World", StringComparison.OrdinalIgnoreCase ) ) score -= 15;
		if ( name.Contains( "(Europe", StringComparison.OrdinalIgnoreCase ) ) score -= 10;
		if ( name.Contains( "Virtual Console", StringComparison.OrdinalIgnoreCase ) ) score += 20;
		if ( name.Contains( "(Beta", StringComparison.OrdinalIgnoreCase ) ) score += 30;
		if ( name.Contains( "(Demo", StringComparison.OrdinalIgnoreCase ) ) score += 30;
		if ( name.Contains( "(Proto", StringComparison.OrdinalIgnoreCase ) ) score += 30;

		return score;
	}
}
