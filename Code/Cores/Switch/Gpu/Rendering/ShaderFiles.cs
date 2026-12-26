using System.Diagnostics;
using System.Threading.Tasks;
using Sandbox.Rendering;

namespace Emulotl.Switch;

public sealed class ShaderFiles
{
	private const int RecentPlays = 240;
	private const int Workers = 5;
	private const int FilesAtOnce = Workers * 4;
	private const double KnownMilliseconds = 0.1;
	private const int InterpreterFiles = 4;

	private readonly List<ShaderFile> _files = new();
	private readonly InterpreterFile[] _interpreters = Enumerable.Range( 0, InterpreterFiles ).Select( place => new InterpreterFile( place ) ).ToArray();
	private readonly CommandList _list = new( "switch_shaders" );
	private int _search;

	public int Play { get; set; }
	public bool CanPlay { get; private set; } = true;
	public bool CanWarm { get; private set; } = true;

	public void Add( ShaderFile file ) => _files.Add( file );

	public InterpreterFile FindInterpreter( ShaderProgram program ) => Array.Find( _interpreters, file => file.CanAdd( program.States ) );

	public void PrepareInterpreters( ShaderProgram program )
	{
		foreach ( InterpreterFile file in _interpreters.Where( file => file.IsNew ) )
			_ = file.Compile( program, [] );
	}

	public void Update()
	{
		if ( !CanPlay || _files.Count == 0 )
			return;

		ShaderFile oldest = _files[0];
		foreach ( ShaderFile file in _files )
		{
			if ( file.LastUse < oldest.LastUse )
				oldest = file;
		}

		if ( IsForgotten( oldest ) )
			_ = FindAll( oldest );
	}

	private bool IsForgotten( ShaderFile file )
	{
		Material probe = file.GetProbe();
		long start = Stopwatch.GetTimestamp();
		_list.Blit( probe );
		_list.Reset();
		return Stopwatch.GetElapsedTime( start ).TotalMilliseconds > KnownMilliseconds;
	}

	private async Task FindAll( ShaderFile found )
	{
		int search = ++_search;
		CanPlay = CanWarm = false;
		ILookup<bool, ShaderFile> files = _files.Where( file => file != found ).ToLookup( file => file.LastPlay + RecentPlays > Play );
		try
		{
			await Find( files[true].ToArray() );
			CanPlay = true;
			foreach ( ShaderFile[] part in files[false].OrderByDescending( file => file.LastUse ).Chunk( FilesAtOnce ) )
			{
				if ( search != _search )
					return;
				await Find( part );
			}
		}
		finally
		{
			CanPlay = true;
			CanWarm |= search == _search;
		}
	}

	private static Task Find( ShaderFile[] files )
	{
		Material[] probes = Array.ConvertAll( files, file => file.GetProbe() );
		return GameTask.WhenAll( Enumerable.Range( 0, Math.Min( Workers, probes.Length ) ).Select( first => GameTask.RunInThreadAsync( () => Find( probes, first ) ) ).ToArray() );
	}

	private static void Find( Material[] probes, int first )
	{
		CommandList list = new( "switch_shaders" );
		for ( int i = first; i < probes.Length; i += Workers )
			list.Blit( probes[i] );
		list.Reset();
	}
}
