namespace Emulotl;

public static class GamePlayHistory
{
	private const string LastPlayedCookieKey = "sgba.game_play_history";
	private const string PlayCountsCookieKey = "sgba.game_play_counts";

	[SkipHotload]
	private static Dictionary<string, long> _lastPlayed;
	[SkipHotload]
	private static Dictionary<string, int> _playCounts;

	private static Dictionary<string, long> LastPlayed => _lastPlayed ??= Load<long>( LastPlayedCookieKey );
	private static Dictionary<string, int> PlayCounts => _playCounts ??= Load<int>( PlayCountsCookieKey );

	public static long LastPlayedAt( string path ) => LastPlayed.GetValueOrDefault( path );

	public static bool HasPlayed( string path ) => LastPlayed.ContainsKey( path );

	public static int PlayCount( string path ) => PlayCounts.GetValueOrDefault( path );

	public static void MarkPlayed( string path )
	{
		LastPlayed[path] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
		PlayCounts[path] = PlayCount( path ) + 1;
		Game.Cookies.Set( LastPlayedCookieKey, LastPlayed );
		Game.Cookies.Set( PlayCountsCookieKey, PlayCounts );
	}

	private static Dictionary<string, T> Load<T>( string cookieKey )
	{
		var history = new Dictionary<string, T>( StringComparer.OrdinalIgnoreCase );
		foreach ( var (path, value) in Game.Cookies.Get<Dictionary<string, T>>( cookieKey, [] ) )
			history[path] = value;
		return history;
	}
}
