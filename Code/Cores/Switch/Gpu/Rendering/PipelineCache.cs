namespace Emulotl.Switch;

public readonly record struct DrawPipeline( Pipeline Pipeline, RecordLayout Layout );

public readonly record struct ComputePipeline( Pipeline Pipeline, StageLayout Layout );

public sealed class PipelineCache
{
	private readonly PipelineArchive _archive;
	private readonly Dictionary<PipelineState, DrawPipeline> _pipelines = new();
	private readonly Dictionary<ulong, Pipeline> _byProgram = new();
	private readonly Dictionary<(TranslatedShader, Vector3Int), ComputePipeline> _computes = new();
	private readonly Dictionary<FillState, Pipeline> _fills = new();
	private readonly List<Pipeline> _basics = new();
	private readonly List<Pipeline> _added = new();
	private readonly List<Pipeline[]> _loaded = new();
	private readonly List<(Pipeline, PipelineTarget)> _targets = new();
	private readonly List<Pipeline[]> _batches = new();
	private int _useCount;

	public PipelineCache( PipelineArchive archive, ShaderCache shaders )
	{
		_archive = archive;
		Get( FillSource.Copy );
		Get( FillSource.Picture );
		KeepBasics();
		bool isIntact = archive is null || archive.TryLoad( shaders, this );
		_loaded.InsertRange( 0, Split( _basics ) );
		foreach ( Pipeline[] batch in _loaded )
		{
			foreach ( Pipeline pipeline in batch )
				pipeline.KeepTargets();
		}

		if ( !isIntact )
			archive.Write( _loaded );
	}

	public void KeepBatch()
	{
		if ( _added.Count > 0 )
			_loaded.Add( [.. _added] );
		_added.Clear();
	}

	public void KeepBasics()
	{
		_basics.AddRange( _added );
		_added.Clear();
	}

	public DrawPipeline Get( PipelineState state )
	{
		if ( _pipelines.TryGetValue( state, out DrawPipeline pipeline ) )
			return pipeline;

		PipelineState copy = state.Copy();
		RecordLayout layout = new( copy );
		ShaderProgram program = ShaderSource.Build( copy, layout );
		return _pipelines[copy] = new DrawPipeline( Find( program ) ?? Add( new Pipeline( program, copy ) ), layout );
	}

	public ComputePipeline Get( TranslatedShader shader, Vector3Int size )
	{
		if ( _computes.TryGetValue( (shader, size), out ComputePipeline compute ) )
			return compute;

		StageLayout layout = new( shader, 0 );
		ShaderProgram program = ShaderSource.Build( shader, layout, size );
		return _computes[(shader, size)] = new ComputePipeline( Find( program ) ?? Add( new Pipeline( program, shader, size ) ), layout );
	}

	public Pipeline Get( ShaderProgram program ) => Find( program ) ?? Add( new Pipeline( program, null ) );

	public Pipeline Get( FillState state )
	{
		if ( !_fills.TryGetValue( state, out Pipeline pipeline ) )
		{
			ShaderProgram program = FillSource.BuildFill( state );
			_fills[state] = pipeline = Find( program ) ?? Add( new Pipeline( program, state ) );
		}

		return pipeline;
	}

	private Pipeline Find( ShaderProgram program ) => _byProgram.GetValueOrDefault( program.Hash );

	private Pipeline Add( Pipeline pipeline )
	{
		_byProgram[pipeline.Hash] = pipeline;
		_added.Add( pipeline );
		return pipeline;
	}

	public void Use( Pipeline pipeline )
	{
		if ( pipeline.FirstUse == int.MaxValue )
			pipeline.FirstUse = _useCount++;
	}

	public void AddTarget( Pipeline pipeline, PipelineTarget target )
	{
		if ( pipeline.AddTarget( target ) && pipeline.IsStored )
			_targets.Add( (pipeline, target) );
	}

	public void TakeBatches( List<Pipeline[]> batches )
	{
		batches.AddRange( _loaded );
		_batches.AddRange( _loaded );
		_loaded.Clear();
		if ( _added.Count > 0 )
			TakeAdded( batches );
		if ( _targets.Count > 0 )
			_archive?.Add( _targets );
		_targets.Clear();
	}

	private void TakeAdded( List<Pipeline[]> batches )
	{
		foreach ( Pipeline[] batch in Split( _added ) )
		{
			batches.Add( batch );
			_batches.Add( batch );
			_archive?.Add( batch );
		}

		_added.Clear();
	}

	public List<Pipeline[]> SortBatches()
	{
		foreach ( Pipeline pipeline in _batches.SelectMany( batch => batch ) )
			pipeline.KeepTargets();
		return _batches.OrderBy( batch => batch.Min( pipeline => pipeline.FirstUse ) ).ToList();
	}

	public static List<Pipeline[]> Split( List<Pipeline> pipelines )
	{
		List<Pipeline[]> batches = new();
		foreach ( IGrouping<bool, Pipeline> group in pipelines.Where( pipeline => !pipeline.IsCompute ).GroupBy( pipeline => pipeline.HasDiscard ) )
			batches.AddRange( group.Chunk( ShaderBatch.Limit ) );
		foreach ( Pipeline pipeline in pipelines )
		{
			if ( pipeline.IsCompute )
				batches.Add( [pipeline] );
		}

		return batches;
	}
}
