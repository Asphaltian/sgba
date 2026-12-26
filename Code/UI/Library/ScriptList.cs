namespace Emulotl;

public sealed class ScriptItem( string name ) : ToggleItem( name )
{
	public TypeDescription Type { get; init; }
}

public sealed class ScriptList : IToggleList
{
	private const string Folder = "scripts";
	private const string Pattern = "*.csx";
	private const string HostOnly = ".server.csx";

	private readonly string _activePath;
	private readonly List<ScriptItem> _scripts = [];

	public static bool HasAny => FindTypes().Any() || FileSystem.Data.FindFile( Folder, Pattern ).Any();

	public IReadOnlyList<ToggleItem> Items => _scripts;

	private ScriptList( GameEntry game )
	{
		_activePath = $"{Folder}/{game.SystemId}/{game.NoIntroName}.txt";
		string[] active = FileSystem.Data.FileExists( _activePath ) ? FileSystem.Data.ReadAllText( _activePath ).Split( '\n' ) : [];
		foreach ( string file in FileSystem.Data.FindFile( Folder, Pattern ) )
		{
			if ( !TryLoad( file ) )
				_scripts.Add( new ScriptItem( file ) { Problem = "#scripts.broken" } );
		}

		foreach ( TypeDescription type in FindTypes().OrderBy( type => type.Title ) )
			_scripts.Add( new ScriptItem( type.Title ) { Type = type, IsOn = active.Contains( type.ClassName ) } );
	}

	public static ScriptList Load( GameEntry game ) => new( game );

	public static void Resume( EmulatorComponent emulator )
	{
		if ( HasAny )
			Load( emulator.Rom ).Start( emulator );
	}

	public void Apply( EmulatorComponent emulator )
	{
		FileSystem.Data.CreateDirectory( System.IO.Path.GetDirectoryName( _activePath ) );
		FileSystem.Data.WriteAllText( _activePath, string.Join( '\n', _scripts.Where( script => script.IsOn ).Select( script => script.Type.ClassName ) ) );
		Start( emulator );
	}

	private void Start( EmulatorComponent emulator )
	{
		foreach ( ScriptItem script in _scripts )
		{
			if ( script.Type != null )
				emulator.SetScript( script.Type, script.IsOn );
		}
	}

	private static IEnumerable<TypeDescription> FindTypes() => TypeLibrary.GetTypes<GameScript>().Where( type => !type.IsAbstract );

	private static bool TryLoad( string file )
	{
		string path = $"{Folder}/{System.IO.Path.GetFileNameWithoutExtension( file )}{HostOnly}";
		var problems = Game.Scripting.LoadFile( path, FileSystem.Data.ReadAllText( $"{Folder}/{file}" ) ).Diagnostics.Where( problem => problem.FilePath == path ).ToArray();
		foreach ( var problem in problems )
			Log.Warning( $"[Emulotl] {problem}" );
		return problems.Length == 0;
	}
}
