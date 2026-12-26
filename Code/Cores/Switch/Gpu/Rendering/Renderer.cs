namespace Emulotl.Switch;

public sealed partial class Renderer : IGpuRenderer
{
	public const int HeapWords = 64 << 20;
	public const int ZeroWord = HeapWords - 1;
	public const int EmptyArguments = PlanQueue.TransientWords;

	private const int EmptyWords = 16;
	private const int ZeroWords = 16;
	private const int SplitWords = 1 << 20;
	private const int AssemblyLimit = 64;
	private const int FirstVertexStage = 0x800;
	private const int SecondVertexStage = 0x810;
	private const int GeometryStage = 0x840;
	private const int PixelStage = 0x850;
	private const int ShaderBase = 0x582;
	private const int PrimitiveRestart = 0x591;
	private const int JumpTableSlot = 1;
	private const int IndexBuffer = 0x5F2;
	private const int IndexSize = 0x5F6;
	private const int AlphaReference = 0x4C4;
	private const int ViewportTransform = 0x280;
	private const int ViewportTransformEnable = 0x64B;
	private const int RasterizeEnable = 0xDF;
	private const int FeedbackEnable = 0x1D1;
	private const int ClearColorValue = 0x360;
	private const int ClearDepthValue = 0x364;
	private const int ClearStencilValue = 0x368;
	private const int ClearFlags = 0x43E;
	private const int StencilWriteMask = 0x4E7;
	private const int GeometryStageIndex = 3;
	private const int PixelStageIndex = 4;
	private const uint AllChannels = 15;
	private const uint SamplesPassed = 0x15;
	private const uint ResetSamples = 1;
	private const int IndirectWords = 4;
	private const int FirstInstanceWord = 3;
	private const int FirstInstanceUniform = 0x644 / sizeof( uint );

	private readonly struct GroupedDraw( int argument, int countPlace, int firstPipeline, bool areLines )
	{
		public readonly int Argument = argument;
		public readonly int CountPlace = countPlace;
		public readonly int FirstPipeline = firstPipeline;
		public readonly bool AreLines = areLines;
	}

	private readonly record struct PassPipeline( Pipeline Pipeline, Pipeline Interpreter = null );

	private readonly HeapAllocator _allocator = new( EmptyArguments + EmptyWords, HeapWords - EmptyArguments - EmptyWords - ZeroWords );
	private readonly BufferCache _buffers;
	private readonly SurfaceCache _surfaces = new();
	private readonly TextureCache _textures;
	private readonly ShaderCache _shaders = new();
	private readonly PipelineCache _pipelines;
	private readonly PipelineState _state = new();
	private readonly PipelineState _run = new();
	private readonly Dictionary<(int, int, SampleGrid), RenderSurface> _placeholders = new();
	private readonly HashSet<string> _reported = new();
	private readonly Dictionary<DrawShape, List<int>> _assemblies = new();
	private readonly List<GroupedDraw> _group = new();
	private readonly List<PassPipeline> _groupPipelines = new();
	private readonly List<(int Target, int Source)> _firstInstances = new();
	private readonly PassPipeline[] _drawPipelines = new PassPipeline[StateReader.TargetCount];
	private readonly RenderSurface[] _targets = new RenderSurface[StateReader.TargetCount];
	private readonly SurfaceBinding[] _bindings = new SurfaceBinding[StateReader.TargetCount];
	private readonly int[] _outputs = new int[StateReader.TargetCount];
	private readonly RenderSurface[] _nextTargets = new RenderSurface[StateReader.TargetCount];
	private readonly int[] _nextOutputs = new int[StateReader.TargetCount];
	private readonly int[] _extents = new int[PipelineState.BufferCount];
	private RenderSurface _depth;
	private RenderSurface _placeholder;
	private DrawShape _shape;
	private int _targetCount;
	private bool _hasLayers;
	private FramePlan _plan;

	public PlanQueue Queue { get; } = new();

	public Renderer( PipelineArchive archive = null )
	{
		_pipelines = new PipelineCache( archive, _shaders );
		_pipelines.TakeStored( Queue );
		_buffers = new BufferCache( _allocator );
		_textures = new TextureCache( _surfaces );
	}

	private void Report( string message )
	{
		if ( _reported.Add( message ) )
			EmuLog.Write( LogCategory.Video, LogLevel.Stub, message );
	}

	private void Prepare( int storageWords = 0 )
	{
		if ( _assemblies.Count >= AssemblyLimit )
			PlaceInterpreted();
		if ( _plan is not null && _plan.HasSpace( SplitWords + storageWords, (_group.Count + 1) * (StateReader.TargetCount + 1) ) )
			return;

		Submit();
		_plan = Queue.Take();
		_buffers.Begin( _plan.Number );
		_surfaces.Sweep( _plan );
		_textures.Sweep( _plan );
	}

	public void Submit()
	{
		if ( _plan is null )
			return;

		PlaceInterpreted();
		AddSteps( _buffers.Steps );
		_targetCount = 0;
		_depth = null;
		Array.Clear( _targets );
		_pipelines.TakeNew( Queue );
		if ( _plan.IsEmpty )
			return;

		Queue.Submit( _plan );
		_plan = null;
	}

	private void PlaceInterpreted()
	{
		FlushGroup();
		foreach ( (DrawShape shape, List<int> records) in _assemblies )
		{
			if ( shape.Interpreted is not { } interpreted || !_plan.HasSpace( interpreted.Size ) )
			{
				_plan.WithdrawInterpreter( shape.Program );
				continue;
			}

			foreach ( int record in records )
				interpreted.WritePlaces( _plan, _plan.Words.AsSpan( record, RecordLayout.HeaderSize ) );
		}

		_assemblies.Clear();
	}

	public void Draw( Engine3D engine, in DrawParameters draw )
	{
		uint[] registers = engine.Registers;
		GpuMemory memory = engine.Memory;
		Primitive primitive = (Primitive)draw.Primitive;
		if ( primitive >= Primitive.Patches )
		{
			Report( $"Primitive {primitive} is not supported" );
			return;
		}

		if ( (registers[SecondVertexStage] & 1) == 0 )
		{
			Report( (registers[FirstVertexStage] & 1) != 0 ? "Only the first vertex program is set" : "No vertex program is set" );
			return;
		}

		Prepare();
		if ( !ReadShaders( engine, memory, primitive ) )
			return;

		bool hasFeedback = registers[FeedbackEnable] != 0;
		if ( _state.Vertex.WritesMemory || hasFeedback )
			RunVertices( engine, memory, draw, primitive, hasFeedback );
		if ( registers[RasterizeEnable] == 0 )
			return;

		if ( _state.Vertex.WritesMemory )
		{
			if ( _state.Vertex.WritesPosition )
				Report( "A vertex program that writes memory is not drawn" );
			return;
		}

		if ( !StateReader.ReadRaster( engine, _state, primitive == Primitive.Points && _state.Geometry is null ) )
			return;

		int layers = _state.IsLayered ? StateReader.CountLayers( engine ) : 1;
		for ( int layer = 0; layer < layers; layer++ )
			DrawLayer( engine, memory, draw, primitive, layer, layers );
	}

	private void RunVertices( Engine3D engine, GpuMemory memory, in DrawParameters draw, Primitive primitive, bool hasFeedback )
	{
		if ( hasFeedback && _state.Geometry is not null )
			Report( "Transform feedback of a geometry program is not supported" );
		if ( draw.CountAddress != 0 )
		{
			Report( "A vertex program that writes memory needs its instance count from the CPU" );
			return;
		}

		uint[] registers = engine.Registers;
		TranslatedShader vertex = _state.Vertex;
		_run.SetShaders( vertex, null, null );
		_run.SetFeedback( hasFeedback ? ReadFeedback( registers ) : null );
		StateReader.ReadVertices( engine, _run );
		Prepare( CountStorageWords( engine, vertex, 0 ) );
		IndexRange indices = ReadIndices( engine, memory, draw, hasFeedback && primitive != Primitive.Points ? primitive : Primitive.PointList );
		if ( indices.Count == 0 || !_plan.HasSpace( 0 ) )
			return;

		(Pipeline pipeline, DrawShape shape) = _pipelines.Get( _run );
		RecordLayout layout = shape.Layout;
		LeaveTargets();
		int record = _plan.Reserve( layout.Size );
		int baseVertex = draw.IsIndexed ? draw.BaseVertex : draw.First;
		if ( !WriteBuffers( engine, memory, _run, layout, record, indices, baseVertex, draw ) )
			return;

		uint[] words = _plan.Words;
		words[record + RecordLayout.BaseVertex] = (uint)baseVertex;
		words[record + RecordLayout.FirstInstance] = (uint)draw.FirstInstance;
		words[record + layout.Indices] = (uint)indices.First;
		words[record + layout.Count] = (uint)indices.Count;
		WriteStage( registers, memory, vertex, GetUniforms( engine, 0 ), layout.Vertex, record, registers[SamplerSelection] != 0 );
		if ( hasFeedback )
			WriteFeedback( engine, memory, _run.Feedback, record + layout.Feedback, indices.Count * draw.InstanceCount );
		AddSteps( _buffers.Steps );
		ref PlanStep step = ref AddDispatch( pipeline, record, new Vector3Int( indices.Count, draw.InstanceCount, 1 ) );
		if ( !CanInterpret( pipeline ) )
			return;

		shape.Assemble();
		if ( shape.Interpreted is { } interpreted )
			Interpret( ref step, interpreted );
	}

	private FeedbackLayout ReadFeedback( uint[] registers )
	{
		Span<uint> words = stackalloc uint[FeedbackLayout.WordCount];
		FeedbackLayout.Read( registers, words );
		return _shaders.GetFeedback( words );
	}

	private void WriteFeedback( Engine3D engine, GpuMemory memory, FeedbackLayout feedback, int at, int vertices )
	{
		for ( int i = 0; i < FeedbackLayout.StreamCount; i++, at += StageLayout.StorageSize )
		{
			uint offset = engine.FeedbackOffsets[i];
			uint length = (uint)(vertices * feedback.GetStride( i ) * sizeof( uint ));
			(ulong address, uint size) = StateReader.GetFeedbackBuffer( engine, i );
			uint space = size > offset ? Math.Min( size - offset, length ) : 0;
			_plan.Words[at] = space == 0 ? 0 : (uint)_buffers.GetWritten( _plan, memory, address + offset, (int)space );
			_plan.Words[at + 1] = space >> 2;
			engine.FeedbackOffsets[i] += space;
		}
	}

	private void DrawLayer( Engine3D engine, GpuMemory memory, in DrawParameters draw, Primitive primitive, int layer, int layers )
	{
		uint[] registers = engine.Registers;
		Prepare( CountStorageWords( engine, _state.Vertex, 0 )
			+ CountStorageWords( engine, _state.Geometry, GeometryStageIndex )
			+ CountStorageWords( engine, _state.Pixel, PixelStageIndex ) );
		int count = ReadTargets( engine, memory, layer, out RenderSurface depth );
		RenderSurface image = _state.Pixel is { Image: { } binding } ? GetImage( engine, binding ) : null;
		if ( count == 0 && depth is null && image is null )
			return;

		PixelRectangle screen = StateReader.GetScreen( engine );
		RenderSurface main = count > 0 ? _nextTargets[0] : depth ?? GetPlaceholder( screen.Right, screen.Bottom, SampleGrid.Single );
		PixelRectangle area = GetArea( engine, main );
		if ( area.IsEmpty )
			return;

		int alphaTest = StateReader.GetAlphaTest( engine );
		_state.IsTested = alphaTest != 0 || area != new PixelRectangle( 0, 0, main.PixelWidth, main.PixelHeight );
		StateReader.ReadCoverage( engine, _state, main );
		StateReader.ReadVertices( engine, _state );
		StateReader.ReadDepth( engine, _state, depth is not null, depth is not null && depth.Kind.HasStencil );
		if ( StateReader.HasSeparateStencilMasks( engine ) )
			Report( "Separate stencil masks are not supported" );
		if ( main.Samples.Count > 1 && StateReader.HasAlphaToOne( engine ) )
			Report( "Alpha to one is not supported" );

		IndexRange indices = ReadIndices( engine, memory, draw, primitive );
		if ( indices.Count == 0 || !_plan.HasSpace( 0 ) )
			return;

		int counter = 0;
		_state.IsCounted = count == 0 && image is null && main.Samples.Count == 1 && !WritesDepth() && Queue.Samples.TryAdd( _plan, out counter );
		if ( !_state.IsCounted )
			Queue.Samples.Skip();

		SetTargets( count, depth, count > 0 ? null : GetPlaceholder( main.Width, main.Height, main.Samples ) );
		bool writesDepth = depth is not null && WritesDepth();
		FindPipelines( engine, count );
		RecordLayout layout = _shape.Layout;
		int record = _plan.Reserve( layout.Size );
		int baseVertex = draw.IsIndexed ? draw.BaseVertex : draw.First;
		if ( !WriteBuffers( engine, memory, _state, layout, record, indices, baseVertex, draw ) )
			return;

		WriteHeader( engine, record, main, area, baseVertex, draw.FirstInstance );
		_plan.Words[record + RecordLayout.Options] = GetOptions( engine, count, alphaTest );
		FindInterpreters( count, record );
		if ( primitive == Primitive.Points )
		{
			_plan.Words[record + layout.Point] = ToBits( StateReader.GetPointSize( engine ) );
			_plan.Words[record + layout.Point + RecordLayout.PointScaleX] = ToBits( 2f / main.PixelWidth );
			_plan.Words[record + layout.Point + RecordLayout.PointScaleY] = ToBits( -2f / main.PixelHeight );
		}

		if ( _state.IsLayered )
			_plan.Words[record + layout.Layer] = (uint)(layer | layers << RecordLayout.LayerBits);

		if ( _state.IsCounted )
			_plan.Words[record + layout.Counter] = (uint)(_plan.Start / FramePlan.Capacity * SampleCounter.Capacity + counter);

		IndexRange corners = indices;
		if ( _state.Geometry is not null )
		{
			_plan.Words[record + layout.Indices] = (uint)indices.First;
			corners = _buffers.GetSequence( _plan, Primitive.Triangles, indices.Count / _state.InputVertices * _state.Geometry.StripTriangles * 3 );
		}

		bool hasSharedIndices = registers[SamplerSelection] != 0;
		WriteStage( registers, memory, _state.Vertex, GetUniforms( engine, 0 ), layout.Vertex, record, hasSharedIndices );
		if ( _state.Geometry is not null )
			WriteStage( registers, memory, _state.Geometry, GetUniforms( engine, GeometryStageIndex ), layout.Geometry, record, hasSharedIndices );
		if ( _state.Pixel is not null )
			WriteStage( registers, memory, _state.Pixel, GetUniforms( engine, PixelStageIndex ), layout.Pixel, record, hasSharedIndices );
		int countPlace = -1;
		if ( draw.CountAddress != 0 )
		{
			countPlace = _buffers.GetWritten( _plan, memory, draw.CountAddress, IndirectWords * sizeof( uint ) );
			TakeFirstInstance( memory, GetUniforms( engine, 0 )[0], layout.Vertex, record, countPlace + FirstInstanceWord );
		}

		if ( _buffers.Steps.Count > 0 )
			AddSteps( _buffers.Steps );

		if ( _hasLayers && writesDepth && !CoversLayers( count ) )
			FlushGroup();
		if ( image is not null )
			BindImage( image );

		int argument = _plan.AddArguments( (uint)corners.Count, (uint)draw.InstanceCount, (uint)corners.First, (uint)(_plan.Start + record) );
		_group.Add( new GroupedDraw( argument, countPlace, _groupPipelines.Count, _state.Geometry is null && IndexConverter.IsLine( primitive ) ) );
		for ( int i = 0; i < Math.Max( count, 1 ); i++ )
			_groupPipelines.Add( _drawPipelines[i] );
		for ( int i = 1; i < count; i++ )
			_hasLayers |= _drawPipelines[i].Pipeline is not null;
		for ( int i = 0; i < count; i++ )
			_surfaces.Touch( _plan, memory, _targets[i] );
		if ( writesDepth )
			_surfaces.Touch( _plan, memory, depth );
		if ( image is not null )
			KeepImage( memory, image );
	}

	private void BindImage( RenderSurface image )
	{
		FlushGroup();
		_plan.AddStep( PlanStepKind.BindImage ).Target = image.Words;
	}

	private void KeepImage( GpuMemory memory, RenderSurface image )
	{
		FlushGroup();
		ref PlanStep step = ref _plan.AddStep( PlanStepKind.CopySlice );
		step.Source = image.Words;
		step.Target = image;
		_surfaces.Touch( _plan, memory, image );
	}

	private static ReadOnlySpan<BufferRange> GetUniforms( Engine3D engine, int stage ) => engine.Uniforms.AsSpan( stage * Engine3D.BuffersPerStage, Engine3D.BuffersPerStage );

	private bool WritesDepth()
	{
		const uint WriteBit = 2;
		const int WriteMaskShift = 24;

		return (_state.Depth & WriteBit) != 0 || _state.Stencil >> WriteMaskShift != 0;
	}

	private bool CoversLayers( int count )
	{
		for ( int i = 1; i < count; i++ )
		{
			if ( _drawPipelines[i].Pipeline is not { Settings: { ColorMask: AllChannels, Blend: 0 } } )
				return false;
		}

		return true;
	}

	private bool ReadShaders( Engine3D engine, GpuMemory memory, Primitive primitive )
	{
		uint[] registers = engine.Registers;
		ulong start = (ulong)registers[ShaderBase] << 32 | registers[ShaderBase + 1];
		TranslatedShader vertex = Read( ShaderStage.Vertex, SecondVertexStage, 0 );
		TranslatedShader geometry = Read( ShaderStage.Geometry, GeometryStage, GeometryStageIndex );
		TranslatedShader pixel = Read( ShaderStage.Fragment, PixelStage, PixelStageIndex );
		ReportMissing( vertex );
		ReportMissing( geometry );
		ReportMissing( pixel );
		if ( vertex.Body is null || geometry is { Body: null } || pixel is { Body: null } )
			return false;

		_state.SetShaders( vertex, geometry, pixel );
		_state.InputVertices = geometry is null ? 0 : primitive switch
		{
			Primitive.Points => 1,
			_ when IndexConverter.IsLine( primitive ) => 2,
			_ => 3,
		};
		if ( geometry is not null && primitive >= Primitive.LinesAdjacency )
			Report( "Adjacent vertices are not given to geometry programs" );
		return true;

		TranslatedShader Read( ShaderStage stage, int register, int index ) => (registers[register] & 1) != 0
			? _shaders.Get( memory, stage, start + registers[register + 1], GetUniforms( engine, index )[JumpTableSlot] )
			: null;
	}

	private void ReportMissing( TranslatedShader shader )
	{
		if ( shader is null )
			return;

		foreach ( string missing in shader.Missing )
			Report( $"Shader feature missing: {missing}" );
	}

	private int ReadTargets( Engine3D engine, GpuMemory memory, int layer, out RenderSurface depth )
	{
		int count = 0;
		int limit = _state.Pixel is null ? 0 : StateReader.CountTargets( engine );
		for ( int i = 0; i < limit; i++ )
		{
			if ( !StateReader.TryGetColor( engine, StateReader.MapTarget( engine, i ), layer, out SurfaceBinding binding ) )
			{
				ReportTarget( engine, StateReader.MapTarget( engine, i ) );
				continue;
			}

			if ( _surfaces.Get( _plan, memory, binding ) is not { } surface )
				continue;

			_nextTargets[count] = surface;
			_bindings[count] = binding;
			_nextOutputs[count] = i;
			count++;
		}

		depth = StateReader.TryGetDepth( engine, layer, out SurfaceBinding depthBinding )
			? _surfaces.Get( _plan, memory, depthBinding )
			: null;
		return count;
	}

	private void ReportTarget( Engine3D engine, int index )
	{
		if ( StateReader.GetColorFormat( engine, index ) is not 0 and uint format )
			Report( $"Render target format 0x{format:X} is not supported" );
	}

	private static PixelRectangle GetArea( Engine3D engine, RenderSurface main )
	{
		PixelRectangle area = new PixelRectangle( 0, 0, main.PixelWidth, main.PixelHeight ).Intersect( StateReader.GetScreen( engine ) );
		area = StateReader.GetScissor( engine, area );
		return engine.Registers[ViewportTransformEnable] != 0 ? area.Intersect( StateReader.GetViewport( engine ) ) : area;
	}

	private void SetTargets( int count, RenderSurface depth, RenderSurface placeholder )
	{
		bool isSame = count == _targetCount && depth == _depth && placeholder == _placeholder;
		for ( int i = 0; i < count && isSame; i++ )
			isSame = _targets[i] == _nextTargets[i] && _outputs[i] == _nextOutputs[i];
		if ( isSame )
		{
			MarkWritten();
			return;
		}

		FlushGroup();
		_targetCount = count;
		_depth = depth;
		_placeholder = placeholder;
		Array.Copy( _nextTargets, _targets, count );
		Array.Copy( _nextOutputs, _outputs, count );
		MarkWritten();
	}

	private void MarkWritten()
	{
		for ( int i = 0; i < _targetCount; i++ )
			_targets[i].IsWritten = true;
		if ( _depth is not null )
			_depth.IsWritten = true;
	}

	private void FindPipelines( Engine3D engine, int count )
	{
		if ( count == 0 )
		{
			_state.ColorMask = 0;
			_state.Blend = 0;
			_drawPipelines[0] = FindPipeline();
			return;
		}

		for ( int i = 0; i < count; i++ )
		{
			StateReader.ReadTarget( engine, _state, _bindings[i], _outputs[i] );
			_drawPipelines[i] = i == 0 || _state.ColorMask != 0 ? FindPipeline() : default;
			if ( i == 0 && count > 1 )
				RepeatDepth();
		}
	}

	private PassPipeline FindPipeline()
	{
		(Pipeline pipeline, _shape) = _pipelines.Get( _state );
		return new PassPipeline( pipeline );
	}

	private void FindInterpreters( int count, int record )
	{
		bool isInterpreted = false;
		for ( int i = 0; i < Math.Max( count, 1 ); i++ )
		{
			Pipeline pipeline = _drawPipelines[i].Pipeline;
			if ( pipeline is null or { IsProven: true } )
				continue;

			if ( pipeline.IsScreenLoop || _shape.IsRefused || _state.IsCounted )
			{
				pipeline.Program.IsAwaited = true;
				continue;
			}

			Pipeline interpreter = _pipelines.GetInterpreter( pipeline.Settings );
			_plan.Words[record + RecordLayout.DepthBias] = (uint)(pipeline.Settings.DepthBias - interpreter.Settings.DepthBias);
			_drawPipelines[i] = new PassPipeline( pipeline, interpreter );
			isInterpreted = true;
		}

		if ( isInterpreted )
			AssembleShape( record );
	}

	private void AssembleShape( int record )
	{
		_shape.Assemble();
		if ( !_assemblies.TryGetValue( _shape, out List<int> records ) )
			_assemblies[_shape] = records = new();
		records.Add( record );
	}

	private void RepeatDepth()
	{
		const uint WriteBit = 2;
		const uint ResultMask = 0xF000;

		_state.StencilFront &= ResultMask;
		_state.StencilBack &= ResultMask;
		if ( (_state.Depth & WriteBit) == 0 )
			return;

		uint function = (_state.Depth >> 4 & 7) switch
		{
			1 or 3 => 3u,
			4 or 6 => 6u,
			_ => 2u,
		};
		_state.Depth = 1 | function << 4;
	}

	private IndexRange ReadIndices( Engine3D engine, GpuMemory memory, in DrawParameters draw, Primitive primitive )
	{
		if ( _state.Geometry is not null && primitive == Primitive.Points )
			primitive = Primitive.PointList;

		uint[] registers = engine.Registers;
		if ( !draw.IsIndexed )
			return _buffers.GetSequence( _plan, primitive, draw.Count );

		bool hasRestart = registers[PrimitiveRestart] != 0;
		uint restart = registers[PrimitiveRestart + 1];
		if ( draw.InlineIndices is not null )
			return _buffers.Convert( _plan, draw.InlineIndices, primitive, hasRestart, restart );

		int size = 1 << (int)(registers[IndexSize] & 3);
		ulong address = ((ulong)registers[IndexBuffer] << 32 | registers[IndexBuffer + 1]) + (ulong)draw.First * (ulong)size;
		return _buffers.GetIndices( _plan, memory, address, size, draw.Count, primitive, hasRestart, restart );
	}

	private void TakeFirstInstance( GpuMemory memory, BufferRange uniforms, StageLayout layout, int record, int source )
	{
		_firstInstances.Add( (_plan.Start + record + RecordLayout.FirstInstance, source) );
		int size = _state.Vertex.UniformSizes[0];
		if ( size <= FirstInstanceUniform )
			return;

		int place = _buffers.Copy( _plan, memory, uniforms.Address, uniforms.Size, size * sizeof( uint ) );
		_plan.Words[record + layout.Uniforms[0]] = (uint)place;
		_firstInstances.Add( (place + FirstInstanceUniform, source) );
	}

	private bool WriteBuffers( Engine3D engine, GpuMemory memory, PipelineState state, RecordLayout layout, int record,
		in IndexRange indices, int baseVertex, in DrawParameters draw )
	{
		Array.Clear( _extents );
		for ( int i = 0; i < PipelineState.AttributeCount; i++ )
		{
			if ( VertexFormat.TryDecode( state.Attributes[i], out VertexFormat format ) )
				_extents[format.Buffer] = Math.Max( _extents[format.Buffer], format.Offset + (format.Components * format.Bits + 7 >> 3) );
		}

		for ( int i = 0; i < PipelineState.BufferCount; i++ )
		{
			if ( layout.Buffers[i] < 0 )
				continue;

			long stride = state.Strides[i];
			long divisor = state.Divisors[i];
			long first = divisor == 0 ? (long)indices.Minimum + baseVertex : draw.FirstInstance;
			long last = divisor == 0 ? (long)indices.Maximum + baseVertex : draw.FirstInstance + (draw.InstanceCount - 1) / divisor;
			if ( stride == 0 || draw.CountAddress != 0 && divisor != 0 )
				first = last = 0;
			first &= ~3L;
			long size = (last - first) * stride + _extents[i];
			if ( draw.CountAddress != 0 && divisor != 0 && stride != 0 )
				size = (long)StateReader.GetVertexBufferSize( engine, i );
			if ( first < 0 || size <= 0 || !_plan.HasSpace( (int)Math.Min( size >> 2, int.MaxValue >> 1 ) + 1 ) )
			{
				Report( $"Vertex buffer of {size} bytes is not supported" );
				return false;
			}

			ulong start = (ulong)(first * stride);
			ulong available = Math.Max( StateReader.GetVertexBufferSize( engine, i ), start ) - start;
			ulong address = StateReader.GetVertexBuffer( engine, i ) + start;
			_plan.Words[record + layout.Buffers[i]] = (uint)(_buffers.Get( _plan, memory, address, available, (int)size ) - first * stride / 4);
		}

		return true;
	}

	private void WriteHeader( Engine3D engine, int record, RenderSurface main, in PixelRectangle area, int baseVertex, int firstInstance )
	{
		uint[] registers = engine.Registers;
		Span<uint> words = _plan.Words.AsSpan( record, RecordLayout.HeaderSize );
		float width = 2f / main.PixelWidth;
		float height = 2f / main.PixelHeight;
		float scaleX = 1f;
		float scaleY = 1f;
		float scaleZ = 1f;
		float translateX = 0f;
		float translateY = 0f;
		float translateZ = 0f;
		if ( registers[ViewportTransformEnable] != 0 )
		{
			scaleX = StateReader.ToFloat( registers[ViewportTransform] );
			scaleY = StateReader.ToFloat( registers[ViewportTransform + 1] );
			scaleZ = StateReader.ToFloat( registers[ViewportTransform + 2] );
			translateX = StateReader.ToFloat( registers[ViewportTransform + 3] );
			translateY = StateReader.ToFloat( registers[ViewportTransform + 4] );
			translateZ = StateReader.ToFloat( registers[ViewportTransform + 5] );
			if ( StateReader.IsNegated( engine ) )
				scaleY = -scaleY;
		}

		words[RecordLayout.ScaleX] = ToBits( scaleX * width );
		words[RecordLayout.ScaleY] = ToBits( -scaleY * height );
		words[RecordLayout.ScaleZ] = ToBits( scaleZ );
		words[RecordLayout.TranslateX] = ToBits( translateX * width - 1f );
		words[RecordLayout.TranslateY] = ToBits( 1f - translateY * height );
		words[RecordLayout.TranslateZ] = ToBits( translateZ );
		words[RecordLayout.BaseVertex] = (uint)baseVertex;
		words[RecordLayout.FirstInstance] = (uint)firstInstance;
		words[RecordLayout.ScissorLeft] = ToBits( area.Left );
		words[RecordLayout.ScissorTop] = ToBits( area.Top );
		words[RecordLayout.ScissorRight] = ToBits( area.Right );
		words[RecordLayout.ScissorBottom] = ToBits( area.Bottom );
		words[RecordLayout.AlphaReference] = registers[AlphaReference];
	}

	private uint GetOptions( Engine3D engine, int count, int alphaTest )
	{
		uint options = (uint)alphaTest << RecordLayout.AlphaTestShift;
		if ( StateReader.IsFaceFlipped( engine, _state.IsPoint ) )
			options |= 1u << RecordLayout.FlipShift;
		options |= (uint)_state.Cull << RecordLayout.CullShift;
		for ( int i = 0; i < count; i++ )
			options |= (uint)_bindings[i].Kind.Range << _outputs[i] * RecordLayout.RangeBits;
		return options;
	}

	private static uint ToBits( float value ) => BitConverter.SingleToUInt32Bits( value );

	private void FlushGroup()
	{
		if ( _group.Count == 0 )
			return;

		int passes = Math.Max( _targetCount, 1 );
		Span<int> arguments = stackalloc int[passes];
		for ( int pass = 0; pass < passes; pass++ )
			arguments[pass] = _targetCount > 0 && _outputs[pass] > 0 ? RepeatArguments( _outputs[pass] ) : -1;
		AddCounts( arguments );
		AddFirstInstances();
		for ( int pass = 0; pass < passes; pass++ )
		{
			RenderSurface color = _targetCount > 0 ? _targets[pass] : _placeholder;
			int repeated = arguments[pass];
			for ( int i = 0; i < _group.Count; )
			{
				GroupedDraw draw = _group[i];
				PassPipeline pipeline = _groupPipelines[draw.FirstPipeline + pass];
				int end = i + 1;
				while ( end < _group.Count && _groupPipelines[_group[end].FirstPipeline + pass] == pipeline
					&& _group[end].AreLines == draw.AreLines && _group[end].Argument == draw.Argument + end - i )
					end++;
				if ( pipeline.Pipeline is not null )
					AddDraw( PlanStepKind.Draw, pipeline, color, _depth, repeated < 0 ? draw.Argument : repeated + i, end - i, draw.AreLines );
				i = end;
			}
		}

		_group.Clear();
		_groupPipelines.Clear();
		_hasLayers = false;
	}

	private void AddCounts( ReadOnlySpan<int> repeated )
	{
		int start = _plan.Count;
		for ( int i = 0; i < _group.Count; i++ )
		{
			if ( _group[i].CountPlace < 0 )
				continue;

			AddCount( _group[i].Argument, _group[i].CountPlace );
			foreach ( int first in repeated )
			{
				if ( first >= 0 )
					AddCount( first + i, _group[i].CountPlace );
			}
		}

		AddPairs( PlanStepKind.CountInstances, start );
	}

	private void AddCount( int argument, int place )
		=> AddPair( argument * FramePlan.ArgumentWords + FramePlan.InstanceCountWord, place );

	private void AddFirstInstances()
	{
		int start = _plan.Count;
		foreach ( (int target, int source) in _firstInstances )
			AddPair( target, source );
		AddPairs( PlanStepKind.CopyEach, start );
		_firstInstances.Clear();
	}

	private void AddPair( int target, int source )
	{
		int at = _plan.Reserve( 2 );
		_plan.Words[at] = (uint)target;
		_plan.Words[at + 1] = (uint)source;
	}

	private void AddPairs( PlanStepKind kind, int start )
	{
		if ( _plan.Count == start )
			return;

		ref PlanStep step = ref _plan.AddStep( kind );
		step.First = _plan.Start + start;
		step.Count = _plan.Count - start >> 1;
	}

	private int RepeatArguments( int output )
	{
		int first = _plan.ArgumentCount;
		foreach ( GroupedDraw draw in _group )
			_plan.RepeatArguments( draw.Argument, (uint)output << RecordLayout.OutputShift );
		return first;
	}

	private void AddDraw( PlanStepKind kind, PassPipeline pass, RenderSurface color, RenderSurface depth, int first, int count, bool areLines = false )
	{
		if ( kind == PlanStepKind.Draw )
		{
			PipelineTarget target = new( color.Format, depth?.Format ?? ImageFormat.None, areLines, color.Samples.HostCount );
			_pipelines.AddTarget( pass.Pipeline, target );
			if ( pass.Interpreter is not null )
				_pipelines.AddTarget( pass.Interpreter, target );
		}

		ref PlanStep step = ref _plan.AddStep( kind );
		step.Pipeline = pass.Pipeline;
		step.Interpreter = pass.Interpreter;
		step.Color = color;
		step.Depth = depth;
		step.First = first;
		step.Count = count;
		step.AreLines = areLines;
	}

	private RenderSurface GetPlaceholder( int width, int height, SampleGrid samples )
	{
		(int, int, SampleGrid) key = (width, height, samples);
		if ( !_placeholders.TryGetValue( key, out RenderSurface surface ) )
		{
			_placeholders[key] = surface = new RenderSurface
			{
				Width = width,
				Height = height,
				Samples = samples,
				Format = ImageFormat.A8,
				Kind = new SurfaceFormat( ImageFormat.A8, 1 ),
			};
			_plan.Create( surface, surface.CreateHost );
		}

		return surface;
	}

	public void DrawTexture( Engine3D engine ) => Report( "Texture draws are not supported" );

	public void Dispatch( ComputeEngine engine, ulong parameters )
	{
		ComputeDescriptor descriptor = ComputeDescriptor.Read( engine.Memory, parameters );
		ulong start = (ulong)engine.Registers[ShaderBase] << 32 | engine.Registers[ShaderBase + 1];
		TranslatedShader shader = _shaders.Get( engine.Memory, ShaderStage.Compute, start + descriptor.Program, descriptor.GetBuffer( JumpTableSlot ), descriptor.Memory );
		ReportMissing( shader );
		Vector3Int groups = new( descriptor.GroupsX, descriptor.GroupsY, descriptor.GroupsZ );
		if ( shader.Body is null || groups.x * groups.y * groups.z == 0 )
			return;

		Span<BufferRange> ranges = stackalloc BufferRange[ComputeDescriptor.BufferCount];
		for ( int i = 0; i < ranges.Length; i++ )
			ranges[i] = descriptor.GetBuffer( i );
		Prepare( CountStorageWords( engine.Memory, shader, ranges ) );

		Vector3Int size = new( descriptor.SizeX, descriptor.SizeY, descriptor.SizeZ );
		ComputePipeline compute = _pipelines.Get( shader, size );
		LeaveTargets();
		int record = _plan.Reserve( compute.Layout.End );
		WriteStage( engine.Registers, engine.Memory, shader, ranges, compute.Layout, record, descriptor.HasSharedIndices );
		AddSteps( _buffers.Steps );
		ref PlanStep step = ref AddDispatch( compute.Pipeline, record, groups * size );
		if ( CanInterpret( compute.Pipeline ) && compute.GetInterpreted() is { } interpreted )
			Interpret( ref step, interpreted );
	}

	private static bool CanInterpret( Pipeline pipeline ) => !pipeline.IsProven && !pipeline.IsScreenLoop;

	private ref PlanStep AddDispatch( Pipeline pipeline, int record, Vector3Int threads )
	{
		ref PlanStep step = ref _plan.AddStep( PlanStepKind.Dispatch );
		step.Pipeline = pipeline;
		step.First = _plan.Start + record;
		step.Threads = threads;
		return ref step;
	}

	private void Interpret( ref PlanStep step, InterpretedProgram interpreted )
	{
		step.Interpreter = _pipelines.ComputeInterpreter;
		step.Place = interpreted.Write( _plan );
	}

	public bool IsWritten( ulong address, int size ) => _buffers.IsWritten( address, size );

	public ulong GetCounter( uint type, ulong address ) => type == SamplesPassed ? Queue.Samples.Report( _plan, address ) : 1;

	public void ResetCounter( uint type )
	{
		if ( type == ResetSamples )
			Queue.Samples.Reset();
	}
}
