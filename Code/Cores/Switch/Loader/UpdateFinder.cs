using System.IO;

namespace Emulotl.Switch;

public static class UpdateFinder
{
	private const string Folder = "roms";

	private static readonly string[] _patterns = ["*.nsp", "*.xci"];

	public static GamePackage Find( BaseFileSystem files, List<GamePackage> packages, GamePackage game, KeySet keys, out Stream stream )
	{
		stream = null;
		GamePackage found = FindNewer( packages, game, game.Meta.Version );
		foreach ( string name in _patterns.SelectMany( pattern => files.FindFile( Folder, pattern ) ) )
		{
			Stream candidate = files.OpenRead( $"{Folder}/{name}" );
			if ( FindNewer( Read( candidate, name, keys ), game, (found ?? game).Meta.Version ) is { } newer )
			{
				stream?.Dispose();
				(found, stream) = (newer, candidate);
				continue;
			}

			candidate.Dispose();
		}

		return found;
	}

	private static GamePackage FindNewer( List<GamePackage> packages, GamePackage game, uint version )
		=> packages
			.Where( package => package.Meta.Kind == PackageKind.Update && package.Meta.ApplicationId == game.Meta.ApplicationId && package.Meta.Version > version )
			.MaxBy( package => package.Meta.Version );

	private static List<GamePackage> Read( Stream stream, string name, KeySet keys )
	{
		try
		{
			return GamePackage.OpenFiles( new StreamFile( stream ) ) is { } files ? GamePackage.ReadAll( files, keys ) : [];
		}
		catch ( Exception ex ) when ( ex is IOException or InvalidDataException or RomException )
		{
			EmuLog.Write( LogCategory.Core, LogLevel.Warn, $"{name} was skipped: {ex.Message}" );
			return [];
		}
	}
}
