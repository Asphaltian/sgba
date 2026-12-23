using System.Threading.Tasks;

namespace Emulotl;

public static class GameLibrary
{
	[SkipHotload]
	private static readonly string[] WirelessAdapterGameCodes = ["BPR", "BPG", "BPE"];

	public static bool UsesWirelessAdapter( string gameCode )
	{
		if ( string.IsNullOrEmpty( gameCode ) )
			return false;

		foreach ( string code in WirelessAdapterGameCodes )
		{
			if ( gameCode.StartsWith( code, StringComparison.OrdinalIgnoreCase ) )
				return true;
		}

		return false;
	}

	public static SessionMode DetectMode( string gameCode ) =>
		UsesWirelessAdapter( gameCode ) ? SessionMode.WirelessAdapter : SessionMode.LinkCable;

	public static async Task<GameEntry> FindMatchAsync( string sha1, string gameCode )
	{
		var candidates = GameEntry.Discover()
			.Where( game => string.Equals( game.GameCode, gameCode ?? string.Empty, StringComparison.OrdinalIgnoreCase ) )
			.ToList();

		foreach ( GameEntry game in candidates )
		{
			GameHashes hashes = await GameHasher.ComputeAsync( game );
			if ( string.Equals( hashes?.Sha1, sha1, StringComparison.OrdinalIgnoreCase ) )
				return game;
		}

		return string.IsNullOrEmpty( gameCode ) ? null : candidates.FirstOrDefault();
	}
}
