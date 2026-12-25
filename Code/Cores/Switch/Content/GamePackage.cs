using System.IO;

namespace Emulotl.Switch;

public sealed class GamePackage
{
	private const int TitleKeyOffset = 0x180;
	private const int TitleKeySize = 16;
	private const string MetaSuffix = ".cnmt.nca";

	private readonly Dictionary<ContentKind, ContentArchive> _contents = new();

	public PackageMeta Meta { get; }

	private GamePackage( PartitionFile files, KeySet keys, PackageMeta meta )
	{
		Meta = meta;
		foreach ( string name in meta.ContentNames )
		{
			if ( files.Find( name ) is null )
				continue;

			ContentArchive archive = Open( files, keys, name );
			_contents.TryAdd( archive.Kind, archive );
		}
	}

	public static PartitionFile OpenFiles( IFileContent source ) => PartitionFile.Matches( source ) ? new PartitionFile( source ) : GameCard.Open( source );

	public static List<GamePackage> ReadAll( PartitionFile files, KeySet keys )
	{
		List<GamePackage> packages = new();
		foreach ( string name in files.Names )
		{
			if ( name.EndsWith( MetaSuffix, StringComparison.OrdinalIgnoreCase ) && Open( files, keys, name ).OpenPartition( 0 ) is { } meta )
				packages.Add( new GamePackage( files, keys, new PackageMeta( FileReading.ReadAll( meta.Find( meta.Names.First() ) ) ) ) );
		}

		return packages;
	}

	public static GamePackage FindGame( List<GamePackage> packages ) => packages.Find( package => package.Meta.Kind == PackageKind.Application );

	private static ContentArchive Open( PartitionFile files, KeySet keys, string name )
	{
		ContentArchive archive = new( files.Find( name ), keys );
		if ( !archive.NeedsTicket )
			return archive;

		if ( files.Find( $"{archive.RightsId}.tik" ) is not { } ticket )
			throw new InvalidDataException( "The game has no ticket" );
		archive.Unlock( FileReading.Read( ticket, TitleKeyOffset, TitleKeySize ) );
		return archive;
	}

	public ContentArchive Find( ContentKind kind ) => _contents.GetValueOrDefault( kind );
}
