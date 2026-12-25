namespace Emulotl.Switch;

public static class GameAssets
{
	public const string ControlName = "control.nacp";
	private const string IconPrefix = "icon_";

	public static ProgramAssets Read( PartitionFile source )
	{
		if ( GamePackage.FindGame( GamePackage.ReadAll( source, KeySet.Open( FileSystem.Data ) ) ) is not { } package )
			return new ProgramAssets( null, null, null, false );
		if ( OpenControl( package ) is not { } files || files.Find( ControlName ) is not { } control )
			return null;

		string icon = files.Names.Where( name => name.StartsWith( IconPrefix, StringComparison.Ordinal ) ).Order( StringComparer.Ordinal ).FirstOrDefault();
		return ControlData.Read( FileReading.ReadAll( control ), icon is null ? null : FileReading.ReadAll( files.Find( icon ) ) );
	}

	public static FileTree OpenControl( GamePackage package ) => package.Find( ContentKind.Control )?.OpenFiles() is { } content ? new FileTree( content ) : null;
}
