using Emulotl.Gba;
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

	public static SessionMode DetectMode( GameEntry game, bool isOriginal ) =>
		isOriginal && game.SystemId == GbaSystem.Profile.Id && UsesWirelessAdapter( game.GameCode ) ? SessionMode.WirelessAdapter : SessionMode.Linked;

	public static async Task<bool> IsOriginalAsync( GameEntry game )
	{
		GameHashes hashes = await GameHasher.ComputeAsync( game );
		return hashes is not null && await LibretroDb.IsOriginalAsync( game, hashes );
	}

	public static async Task<GameEntry> FindMatchAsync( string systemId, string sha1, string gameCode, bool isOriginal )
	{
		var candidates = GameEntry.Discover()
			.Where( game => game.SystemId == systemId )
			.Where( game => string.Equals( game.GameCode, gameCode ?? string.Empty, StringComparison.OrdinalIgnoreCase ) )
			.ToList();

		foreach ( GameEntry game in candidates )
		{
			GameHashes hashes = await GameHasher.ComputeAsync( game );
			if ( string.Equals( hashes?.Sha1, sha1, StringComparison.OrdinalIgnoreCase ) )
				return game;
		}

		if ( !isOriginal || string.IsNullOrEmpty( gameCode ) )
			return null;

		foreach ( GameEntry game in candidates )
		{
			if ( await IsOriginalAsync( game ) )
				return game;
		}

		return null;
	}
}
