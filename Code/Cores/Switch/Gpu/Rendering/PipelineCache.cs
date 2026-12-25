using System.Collections.Concurrent;

namespace Emulotl.Switch;

public readonly record struct DrawPipeline( Pipeline Pipeline, DrawShape Shape );

public readonly record struct ComputePipeline( Pipeline Pipeline, StageLayout Layout );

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
	private readonly ulong _fill;
	private readonly ulong _interpreter;

	public Pipeline Copy { get; }
	public Pipeline Picture { get; }

	public PipelineCache( PipelineArchive archive, ShaderCache shaders )
	{
		_archive = archive;
		Copy = Find( Add( FillSource.BuildCopy() ), FillSource.PictureSettings, FillSource.BuildCopy );
		Picture = Find( Add( FillSource.BuildPicture() ), FillSource.PictureSettings, FillSource.BuildPicture );
		_fill = Add( FillSource.BuildFill() );
		foreach ( FillState fill in FillSource.CommonFills )
			Get( fill );
		_interpreter = Add( InterpreterSource.Build() );
		GetInterpreter( FillSource.PictureSettings ).AddTarget( new PipelineTarget( ImageFormat.RGBA8888, ImageFormat.None, false, 1 ) );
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
	}

	public void KeepBatch()
	{
		Close( _newPrograms );
		_batches.AddRange( Split( _newPrograms ) );
		_newPrograms.Clear();
	}

	private static void Close( List<ShaderProgram> programs )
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
		_newPipelines.Add( pipeline );
		return _bySettings[(hash, settings)] = pipeline;
	}

	public void AddTarget( Pipeline pipeline, PipelineTarget target )
	{
		if ( pipeline.AddTarget( target ) )
			_newVariants.Add( new PipelineVariant( pipeline, target ) );
	}

	public void TakeStored( List<ProgramBatch> batches ) => batches.AddRange( _batches.Select( ProgramBatch.Describe ) );

	public void TakeNew( ConcurrentQueue<ProgramBatch> batches )
	{
		Close( _newPrograms );
		foreach ( ShaderProgram[] programs in Split( _newPrograms ) )
		{
			_batches.Add( programs );
			batches.Enqueue( new ProgramBatch( programs, [] ) );
			_archive?.Add( _newPipelines.Where( pipeline => programs.Contains( pipeline.Program ) ).ToArray() );
		}

		if ( _newPipelines.Count > 0 )
			_archive?.Add( _newPipelines.Where( pipeline => !_newPrograms.Contains( pipeline.Program ) ).ToArray() );
		if ( _newVariants.Count > 0 )
		{
			batches.Enqueue( new ProgramBatch( [], [.. _newVariants] ) );
			_archive?.Add( _newVariants );
		}

		_newPrograms.Clear();
		_newPipelines.Clear();
		_newVariants.Clear();
	}

	private static List<ShaderProgram[]> Split( List<ShaderProgram> programs )
	{
		ILookup<bool, ShaderProgram> byAlone = programs.ToLookup( program => program.IsAlone );
		List<ShaderProgram[]> batches = byAlone[true].Chunk( 1 ).ToList();
		foreach ( var group in byAlone[false].GroupBy( program => (!program.IsAwaited, program.HasDiscard) ).OrderBy( group => group.Key ) )
			batches.AddRange( group.Chunk( ShaderBatch.Limit ) );
		return batches;
	}
}
