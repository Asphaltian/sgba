using System.Diagnostics;
using System.Threading.Tasks;
using Sandbox.Rendering;

namespace Emulotl.Switch;

public sealed class ShaderFiles
{
	private const int RecentPlays = 240;
	private const int Workers = 8;
	private const double KnownMilliseconds = 0.1;

	private readonly List<ShaderFile> _files = new();
	private readonly CommandList _list = new( "switch_shaders" );
	private int _refresh;
	private bool _isFindingRest;

	public int Play { get; set; }
	public bool CanPlay { get; private set; } = true;
	public bool CanWarm { get; private set; } = true;

	public void Add( ShaderFile file ) => _files.Add( file );

	public void Update()
	{
		if ( !CanPlay )
			return;

		ShaderFile oldest = null;
		ShaderFile unknown = null;
		foreach ( ShaderFile file in _files )
		{
			if ( file.Refresh != _refresh )
				unknown ??= file;
			else if ( oldest is null || file.LastUse < oldest.LastUse )
				oldest = file;
		}

		if ( (oldest ?? unknown) is not { } probe )
			return;

		if ( IsForgotten( probe ) )
			_ = Refresh( ++_refresh );
		else if ( unknown is not null && !_isFindingRest )
			_ = FindRest( unknown, _refresh );
		probe.Refresh = _refresh;
	}

	private bool IsForgotten( ShaderFile file )
	{
		Material probe = file.GetProbe();
		long start = Stopwatch.GetTimestamp();
		_list.Blit( probe );
		_list.Reset();
		return Stopwatch.GetElapsedTime( start ).TotalMilliseconds > KnownMilliseconds;
	}

	private async Task Refresh( int refresh )
	{
		CanPlay = CanWarm = false;
		ILookup<bool, ShaderFile> recent = _files.Where( file => file.LastUse + RecentPlays > Play ).ToLookup( file => file.LastPlay + RecentPlays > Play );
		try
		{
			await Find( recent[true] );
			Mark( recent[true], refresh );
			CanPlay = true;
			await Find( recent[false] );
			Mark( recent[false], refresh );
		}
		finally
		{
			CanPlay = true;
			CanWarm |= refresh == _refresh;
		}
	}

	private async Task FindRest( ShaderFile file, int refresh )
	{
		_isFindingRest = true;
		try
		{
			await Find( [file] );
			file.Refresh = refresh;
		}
		finally
		{
			_isFindingRest = false;
		}
	}

	private static void Mark( IEnumerable<ShaderFile> files, int refresh )
	{
		foreach ( ShaderFile file in files )
			file.Refresh = refresh;
	}

	private static Task Find( IEnumerable<ShaderFile> files )
	{
		Material[] probes = files.Select( file => file.GetProbe() ).ToArray();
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
