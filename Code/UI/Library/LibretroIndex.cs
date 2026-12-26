using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Emulotl;

internal readonly record struct IndexSource( string Repository, string Tree, string Extension, string CachePath );

internal sealed class LibretroIndex
{
	private const string RepositoriesUrl = "https://api.github.com/repos/";
	private const int CacheDays = 14;
	private const int RetrySeconds = 300;

	private static Dictionary<IndexSource, Task<LibretroIndex>> _tasks = [];
	private static Dictionary<IndexSource, RealTimeUntil> _retryAt = [];

	private readonly Dictionary<string, string> _byName = [];
	private readonly Dictionary<string, List<string>> _byTitle = [];

	public bool FromCache { get; }

	private LibretroIndex( IEnumerable<string> names, bool fromCache )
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

	public string Find( GameEntry game, bool sameRegion = false )
	{
		if ( _byName.TryGetValue( Normalize( game.NoIntroName ), out string exact ) )
			return exact;

		if ( !_byTitle.TryGetValue( Normalize( game.DisplayTitle ), out var releases ) )
			return null;

		return releases
			.Where( name => !sameRegion || SharesRegion( name, game.Region ) )
			.MinBy( name => Score( name, game ) );
	}

	public static Task<LibretroIndex> GetAsync( IndexSource source )
	{
		if ( _tasks.TryGetValue( source, out var task ) )
			return task;

		if ( _retryAt.TryGetValue( source, out RealTimeUntil retry ) && !retry )
			return Task.FromResult<LibretroIndex>( null );

		return Load( source, refresh: false );
	}

	public static Task<LibretroIndex> RefreshAsync( IndexSource source, LibretroIndex outdated )
	{
		if ( _tasks.TryGetValue( source, out var task ) && (!task.IsCompletedSuccessfully || task.Result != outdated) )
			return task;

		if ( _retryAt.TryGetValue( source, out RealTimeUntil retry ) && !retry )
			return Task.FromResult( outdated );

		return Load( source, refresh: true );
	}

	private static Task<LibretroIndex> Load( IndexSource source, bool refresh )
	{
		var task = LoadAsync( source, refresh );
		if ( !task.IsCompleted )
			_tasks[source] = task;
		return task;
	}

	private static async Task<LibretroIndex> LoadAsync( IndexSource source, bool refresh )
	{
		string[] cached = ReadCache( source.CachePath, out bool stale );
		bool fromCache = true;

		if ( cached == null || stale || refresh )
		{
			try
			{
				string[] names = await RequestNamesAsync( source );
				FileSystem.Data.CreateDirectory( System.IO.Path.GetDirectoryName( source.CachePath ) );
				FileSystem.Data.WriteAllText( source.CachePath, $"{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}\n{string.Join( '\n', names )}" );
				cached = names;
				fromCache = false;
			}
			catch ( Exception ex )
			{
				Log.Warning( $"[Emulotl] Listing {source.Tree} failed: {ex.Message}" );
				_retryAt[source] = RetrySeconds;
			}
		}

		if ( cached == null )
		{
			_tasks.Remove( source );
			return null;
		}

		var index = new LibretroIndex( cached, fromCache );
		_tasks[source] = Task.FromResult( index );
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

	private static async Task<string[]> RequestNamesAsync( IndexSource source )
	{
		using var response = await Http.RequestAsync( $"{RepositoriesUrl}{source.Repository}/git/trees/master:{source.Tree}" );
		if ( response.StatusCode == HttpStatusCode.NotFound )
			return [];

		response.EnsureSuccessStatusCode();
		byte[] body = await response.Content.ReadAsByteArrayAsync();
		return await GameTask.RunInThreadAsync( () => ParseTree( body, source.Extension ) );
	}

	private static string[] ParseTree( byte[] body, string extension )
	{
		using var document = JsonDocument.Parse( body );
		var names = new List<string>();
		foreach ( JsonElement entry in document.RootElement.GetProperty( "tree" ).EnumerateArray() )
		{
			string path = entry.GetProperty( "path" ).GetString();
			if ( path.EndsWith( extension, StringComparison.OrdinalIgnoreCase ) )
				names.Add( path[..^extension.Length] );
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

	private static HashSet<string> TagsOf( string name )
	{
		return [.. Regex.Matches( name, "\\([^)]*\\)" ).Select( match => match.Value )];
	}

	private static bool SharesRegion( string name, string region )
	{
		return string.IsNullOrWhiteSpace( region )
			|| region == "World"
			|| name.Contains( "(World", StringComparison.OrdinalIgnoreCase )
			|| TagsOf( name ).Any( tag => region.Split( ", " ).Any( tag.Contains ) );
	}

	private static int Score( string name, GameEntry game )
	{
		HashSet<string> different = TagsOf( name );
		different.SymmetricExceptWith( TagsOf( game.NoIntroName ) );
		int score = different.Count;

		if ( SharesRegion( name, game.Region ) ) score -= 30;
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
