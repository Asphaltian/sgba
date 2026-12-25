using System.Threading;
using System.Threading.Tasks;

namespace Emulotl.Switch;

public sealed class PipelineMerger
{
	private const int PollMilliseconds = 100;
	private const int SmallBatch = ShaderBatch.Limit / 2;
	private const int SmallBatchesToMerge = 8;

	private static PipelineMerger _current;

	private readonly CancellationTokenSource _cancellation = new();
	private readonly BaseFileSystem _files;
	private readonly string _path;

	private PipelineMerger( BaseFileSystem files, string path )
	{
		_files = files;
		_path = path;
	}

	public static void Start( BaseFileSystem files, string path, List<Pipeline[]> batches )
	{
		Cancel();
		_current = new PipelineMerger( files, path );
		_ = _current.Run( batches );
	}

	public static void Cancel()
	{
		if ( _current is not { } merger )
			return;

		lock ( merger._cancellation )
			merger._cancellation.Cancel();
		_current = null;
	}

	private async Task Run( List<Pipeline[]> sorted )
	{
		await GameTask.RunInThreadAsync( () => Save( sorted ) );
		List<Pipeline[]> batches = await GameTask.RunInThreadAsync( Read );
		List<Pipeline[]> small = batches.Where( IsSmall ).ToList();
		if ( small.Count < SmallBatchesToMerge )
			return;

		foreach ( Pipeline[] group in PipelineCache.Split( small.SelectMany( batch => batch ).ToList() ) )
		{
			if ( !await TryCompile( group ) )
				return;

			HashSet<Pipeline> merged = [.. group];
			int first = batches.FindIndex( batch => batch.Any( merged.Contains ) );
			batches.RemoveAll( batch => IsSmall( batch ) && batch.All( merged.Contains ) );
			batches = batches.Select( batch => IsSmall( batch ) ? batch.Where( pipeline => !merged.Contains( pipeline ) ).ToArray() : batch ).ToList();
			batches.Insert( Math.Min( first, batches.Count ), group );
			await GameTask.RunInThreadAsync( () => Save( batches ) );
		}
	}

	private static bool IsSmall( Pipeline[] batch ) => batch.Length < SmallBatch && batch[0].State is not null;

	private List<Pipeline[]> Read()
	{
		List<Pipeline[]> batches = new();
		new PipelineCache( new PipelineArchive( _files, _path ), new ShaderCache() ).TakeBatches( batches );
		return batches;
	}

	private async Task<bool> TryCompile( Pipeline[] group )
	{
		if ( IsStopped() )
			return false;

		ShaderBatch batch = new( group, null, _cancellation.Token );
		while ( !batch.IsFinished )
		{
			await GameTask.DelayRealtime( PollMilliseconds );
			if ( IsStopped() )
				return false;
		}

		return batch.IsCompiled;
	}

	private bool IsStopped()
	{
		if ( EmulatorComponent.Current?.Core is not null )
			_cancellation.Cancel();
		return _cancellation.IsCancellationRequested;
	}

	private void Save( List<Pipeline[]> batches )
	{
		lock ( _cancellation )
		{
			if ( !_cancellation.IsCancellationRequested )
				new PipelineArchive( _files, _path ).Write( batches );
		}
	}
}
