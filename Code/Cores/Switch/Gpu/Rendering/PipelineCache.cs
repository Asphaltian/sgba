namespace Emulotl.Switch;

public readonly record struct DrawPipeline( Pipeline Pipeline, DrawShape Shape );

public sealed class PipelineCache
{
	private readonly PipelineArchive _archive;
	private readonly Dictionary<PipelineState, DrawPipeline> _pipelines = new();
	private readonly Dictionary<PipelineState, DrawShape> _shapes = new();
	private readonly Dictionary<ulong, List<ShaderProgram>> _programs = new();
	private readonly Dictionary<(ulong Program, RenderSettings Settings), Pipeline> _bySettings = new();
	private readonly Dictionary<(TranslatedShader, Vector3Int), ComputePipeline> _computes = new();
	private readonly Dictionary<FillState, Pipeline> _fills = new();
	private readonly List<ShaderProgram> _basics = new();
	private readonly List<ShaderProgram> _newPrograms = new();
	private readonly List<Pipeline> _newPipelines = new();
	private readonly List<PipelineVariant> _newVariants = new();
	private readonly List<ShaderProgram[]> _batches = new();
	private readonly List<ShaderProgram[]> _merges = new();
	private readonly ulong _fill;
	private readonly ulong _interpreter;

	public Pipeline Copy { get; }
	public Pipeline DepthCopy { get; }
	public Pipeline Picture { get; }
	public Pipeline Words { get; }
	public Pipeline[] StencilTests { get; } = new Pipeline[FillSource.StencilBits];
	public Pipeline[] StencilCopies { get; } = new Pipeline[FillSource.StencilBits];
	public Pipeline ComputeInterpreter { get; }

	public PipelineCache( PipelineArchive archive, ShaderCache shaders )
	{
		_archive = archive;
		Copy = Find( Add( FillSource.BuildCopy() ), FillSource.PictureSettings, FillSource.BuildCopy );
		DepthCopy = Find( Add( FillSource.BuildDepthCopy() ), new FillState( 0, true, 0, 0 ).Settings, FillSource.BuildDepthCopy );
		Picture = Find( Add( FillSource.BuildPicture() ), FillSource.PictureSettings, FillSource.BuildPicture );
		Words = Find( Add( FillSource.BuildWords() ), FillSource.PictureSettings, FillSource.BuildWords );
		_fill = Add( FillSource.BuildFill() );
		ulong stencil = Add( FillSource.BuildStencilCopy() );
		for ( int i = 0; i < FillSource.StencilBits; i++ )
		{
			StencilTests[i] = Find( _fill, FillSource.GetStencilTest( i ), FillSource.BuildFill );
			StencilCopies[i] = Find( stencil, FillSource.GetStencilWrite( i ), FillSource.BuildStencilCopy );
		}

		foreach ( FillState fill in FillSource.CommonFills )
			Get( fill );
		_interpreter = Add( InterpreterSource.Build() );
		GetInterpreter( FillSource.PictureSettings ).AddTarget( new PipelineTarget( ImageFormat.RGBA8888, ImageFormat.None, false, 1 ) );
		ComputeInterpreter = Find( Add( InterpreterSource.BuildCompute() ), default, InterpreterSource.BuildCompute );
		KeepBasics();
		bool isIntact = archive is null || archive.TryLoad( shaders, this );
		foreach ( DrawPipeline known in _pipelines.Values )
			GetInterpreter( known.Pipeline.Settings );
		Close( _basics );
		_batches.InsertRange( 0, Split( _basics ) );
		_newPipelines.Clear();
		_newVariants.Clear();
		if ( !isIntact )
			archive.Write( _batches );
		Merge( archive?.MergeCount ?? 0 );
	}

	private void Merge( int doneCount )
	{
		Dictionary<bool, List<ShaderProgram[]>> parts = new() { [false] = new(), [true] = new() };
		foreach ( ShaderProgram[] batch in _batches.Where( batch => !batch[0].IsAlone && !_basics.Contains( batch[0] ) ).ToArray() )
		{
			List<ShaderProgram[]> open = parts[batch[0].HasDiscard];
			open.Add( batch );
			if ( open.Sum( part => part.Length ) < ShaderBatch.MergeLimit )
				continue;

			ShaderProgram[] merged = open.SelectMany( part => part ).ToArray();
			if ( doneCount-- > 0 )
			{
				_batches.RemoveAll( open.Contains );
				_batches.Add( merged );
			}
			else
			{
				_merges.Add( merged );
			}

			open.Clear();
		}
	}

	public void KeepBatch()
	{
		Close( _newPrograms );
		_batches.AddRange( Split( _newPrograms ) );
		_newPrograms.Clear();
	}

	private static void Close( IEnumerable<ShaderProgram> programs )
	{
		foreach ( ShaderProgram program in programs )
			program.Close();
	}

	public void KeepBasics()
	{
		_basics.AddRange( _newPrograms );
		_newPrograms.Clear();
	}

	public DrawPipeline Get( PipelineState state )
		=> _pipelines.TryGetValue( state, out DrawPipeline pipeline ) ? pipeline : Create( state );

	private DrawPipeline Create( PipelineState state )
	{
		PipelineState shape = state.GetShape();
		if ( !_shapes.TryGetValue( shape, out DrawShape known ) )
		{
			known = new DrawShape( shape );
			known.Program = Add( known.Build() );
			_shapes[shape] = known;
		}

		PipelineState copy = state.Copy();
		Pipeline pipeline = Find( known.Program, copy.Settings, known.Build, copy );
		if ( pipeline.Program.IsCompute )
			_newVariants.Add( new PipelineVariant( pipeline, default ) );
		return _pipelines[copy] = new DrawPipeline( pipeline, known );
	}

	public ComputePipeline Get( TranslatedShader shader, Vector3Int size )
		=> _computes.TryGetValue( (shader, size), out ComputePipeline compute ) ? compute : Create( shader, size );

	private ComputePipeline Create( TranslatedShader shader, Vector3Int size )
	{
		StageLayout layout = new( shader, 0 );
		Pipeline pipeline = Find( Add( ShaderSource.Build( shader, layout, size ) ), default, () => ShaderSource.Build( shader, layout, size ) );
		_newVariants.Add( new PipelineVariant( pipeline, default ) );
		return _computes[(shader, size)] = new ComputePipeline( pipeline, layout );
	}

	public Pipeline Get( FillState state )
	{
		if ( !_fills.TryGetValue( state, out Pipeline pipeline ) )
			_fills[state] = pipeline = Find( _fill, state.Settings, FillSource.BuildFill, fill: state );
		return pipeline;
	}

	public Pipeline GetInterpreter( in RenderSettings settings ) => Find( _interpreter, settings.ForInterpreter(), InterpreterSource.Build );

	private ulong Add( ShaderProgram program )
	{
		if ( !_programs.ContainsKey( program.Hash ) )
		{
			_programs[program.Hash] = [program];
			_newPrograms.Add( program );
		}

		return program.Hash;
	}

	private Pipeline Find( ulong hash, in RenderSettings settings, Func<ShaderProgram> rebuild, PipelineState state = null, FillState? fill = null )
		=> _bySettings.TryGetValue( (hash, settings), out Pipeline pipeline ) ? pipeline : Create( hash, settings, rebuild, state, fill );

	private Pipeline Create( ulong hash, RenderSettings settings, Func<ShaderProgram> rebuild, PipelineState state, FillState? fill )
	{
		List<ShaderProgram> builds = _programs[hash];
		ShaderProgram program = builds.Find( build => build.Covers( settings ) );
		if ( program is null )
		{
			program = rebuild();
			builds.Add( program );
			_newPrograms.Add( program );
		}

		Pipeline pipeline = new( program, settings ) { State = state, Fill = fill };
		program.Pipelines.Add( pipeline );
		program.IsAwaited |= program.IsCompute || pipeline.IsScreenLoop;
		_newPipelines.Add( pipeline );
		return _bySettings[(hash, settings)] = pipeline;
	}

	public void AddTarget( Pipeline pipeline, PipelineTarget target )
	{
		if ( pipeline.AddTarget( target ) )
			_newVariants.Add( new PipelineVariant( pipeline, target ) );
	}

	public void TakeStored( PlanQueue queue )
	{
		queue.StoredBatches.AddRange( _batches.OrderBy( programs => !programs.Any( program => program.IsAwaited || _basics.Contains( program ) ) ).Select( ProgramBatch.Describe ) );
		foreach ( ShaderProgram[] programs in _merges )
			queue.Merges.Enqueue( new ProgramBatch( programs, [] ) );
	}

	public void TakeNew( PlanQueue queue )
	{
		if ( _newPrograms.Count > 0 )
			TakePrograms( queue );
		if ( _newPipelines.Count > 0 )
			_archive?.Add( Remove( _newPipelines, pipeline => !_newPrograms.Contains( pipeline.Program ) ) );
		if ( _newVariants.Count > 0 && Remove( _newVariants, variant => !_newPrograms.Contains( variant.Pipeline.Program ) ) is { Length: > 0 } variants )
		{
			queue.NewBatches.Enqueue( new ProgramBatch( [], variants ) );
			_archive?.Add( variants );
		}

		_archive?.AddMerges( queue.TakeMerged() );
	}

	private void TakePrograms( PlanQueue queue )
	{
		long frame = queue.PlayedFrame;
		List<ShaderProgram[]> batches = Split( _newPrograms.OrderByDescending( program => program.GetCost( frame ) ) );
		foreach ( ShaderProgram[] programs in batches.OrderByDescending( batch => batch.Sum( program => program.GetCost( frame ) ) ) )
		{
			bool isUrgent = programs[0].IsAlone || programs[0].IsAwaited;
			if ( !isUrgent && queue.IsBacklogged )
				continue;

			queue.IsBacklogged |= !isUrgent;
			Close( programs );
			_batches.Add( programs );
			_newPrograms.RemoveAll( programs.Contains );
			queue.NewBatches.Enqueue( new ProgramBatch( programs, [] ) );
			_archive?.Add( Remove( _newPipelines, pipeline => programs.Contains( pipeline.Program ) ) );
		}

		queue.IsHolding = _newPrograms.Count > 0;
	}

	private static T[] Remove<T>( List<T> items, Predicate<T> isTaken )
	{
		T[] taken = items.FindAll( isTaken ).ToArray();
		items.RemoveAll( isTaken );
		return taken;
	}

	private static List<ShaderProgram[]> Split( IEnumerable<ShaderProgram> programs )
	{
		ILookup<bool, ShaderProgram> byAlone = programs.ToLookup( program => program.IsAlone );
		List<ShaderProgram[]> batches = byAlone[true].Chunk( 1 ).ToList();
		foreach ( var group in byAlone[false].GroupBy( program => (!program.IsAwaited, program.HasDiscard) ).OrderBy( group => group.Key ) )
			batches.AddRange( group.Chunk( ShaderBatch.Limit ) );
		return batches;
	}
}
