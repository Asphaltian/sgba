using System.Security.Cryptography;
using System.Threading.Tasks;
using Sandbox.Utility;

namespace Emulotl;

public sealed record GameHashes( string Md5, string Sha1, string Crc );

internal static class GameHasher
{
	private static Dictionary<string, Task<GameHashes>> _hashes = new( StringComparer.OrdinalIgnoreCase );

	public static async Task<GameHashes> ComputeAsync( GameEntry game )
	{
		if ( game is null )
			return null;

		if ( !_hashes.TryGetValue( game.Path, out var task ) )
		{
			task = GameTask.RunInThreadAsync( () => Compute( game.FileSystem, game.Path ) );
			_hashes[game.Path] = task;
		}

		try
		{
			return await task;
		}
		catch ( Exception ex )
		{
			_hashes.Remove( game.Path );
			Log.Warning( $"[Emulotl] Failed to hash {game.DisplayTitle}: {ex.Message}" );
			return null;
		}
	}

	private static GameHashes Compute( BaseFileSystem fileSystem, string path )
	{
		using System.IO.Stream stream = fileSystem.OpenRead( path );
		if ( stream.Length > Array.MaxLength )
			return null;

		byte[] bytes = new byte[stream.Length];
		stream.ReadExactly( bytes );
		return new GameHashes(
			Convert.ToHexString( MD5.HashData( bytes ) ),
			Convert.ToHexString( SHA1.HashData( bytes ) ),
			Crc32.FromBytes( bytes ).ToString( "X8" ) );
	}
}
