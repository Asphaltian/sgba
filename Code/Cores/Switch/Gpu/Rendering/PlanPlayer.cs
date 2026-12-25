using System.Diagnostics;
using Sandbox.Rendering;

namespace Emulotl.Switch;

public sealed class PlanPlayer
{
	private readonly record struct Variant( Pipeline Pipeline, PipelineTarget Target );

	private sealed class Warming( Variant variant )
	{
		public readonly Variant Variant = variant;
		public int Draws;
		public RealTimeSince Age = 0f;
	}

	private const int DrawsToStart = 3;
	private const int StartsAtOnce = 4;
	private const float ShortestWarming = 0.5f;
	private const float LongestWarming = 8f;
	private const float WarmingDecay = 0.95f;
	private const double ProofMilliseconds = 8;
	private const float ProofInterval = 0.1f;
	private const int RetireDelay = 4;
	private const int WarmingSize = 8;
	private const int WarmingLimit = 128;
	private const int ColdLimit = 4;
	private const int BitmapSize = 8;
	private const int StepsAtOnce = 256;
	private const int FewSteps = 32;
	private const int ManyCreations = 256;
	private const double PlayMilliseconds = 10;
	private const double FinishMilliseconds = 3;
	private const double ReleaseMilliseconds = 1;
	private const uint EmptyArgument = (Renderer.EmptyArguments + FramePlan.ArgumentWords - 1) / FramePlan.ArgumentWords;
	private const ResourceState Readable = ResourceState.PixelShaderResource | ResourceState.NonPixelShaderResource;

	private readonly CommandList _list = new( "switch_frame" );
	private readonly ComputeShader _slice = new( "shaders/switch_slice.shader" );
	private readonly ComputeShader _words = new( "shaders/switch_words.shader" );
	private readonly HashSet<Pipeline> _proven = new();
	private readonly HashSet<HostImage> _images = new();
	private readonly HashSet<HostImage> _copied = new();
	private readonly RenderAttributes _attributes = new();
	private readonly HashSet<Variant> _ready = new();
	private readonly HashSet<Variant> _started = new();
	private readonly List<Warming> _warming = new();
	private readonly Queue<Variant> _stored = new();
	private readonly HashSet<Variant> _cold = new();
	private readonly Dictionary<(ImageFormat, ImageFormat, int), RenderTarget> _warmingTargets = new();
	private readonly Dictionary<(HostImage, HostImage), RenderTarget> _targets = new();
	private readonly List<Pipeline[]> _waiting = new();
	private readonly HashSet<Pipeline> _needed = new();
	private readonly HashSet<HostImage> _sources = new();
	private readonly ShaderFiles _files = new();
	private readonly List<ShaderBatch> _batches = new();
	private readonly List<ShaderBatch> _retries = new();
	private readonly Queue<(int Play, HostImage Image)> _retired = new();
	private readonly Bitmap _bitmap = new( BitmapSize, BitmapSize );
	private readonly Texture _output = Texture.CreateRenderTarget()
		.WithSize( WarmingSize, WarmingSize )
		.WithFormat( ImageFormat.RGBA8888 )
		.WithUAVBinding( false )
		.Create( "switch_view" );
	private readonly GpuBuffer<uint> _heap;
	private readonly GpuBuffer<GpuBuffer.IndirectDispatchArguments> _nothing = new( 1, GpuBuffer.UsageFlags.IndirectDrawArguments, "switch_nothing" );
	private readonly Scene _scene;
	private readonly CameraComponent _camera;
	private int _plays;
	private int _nextStep;
	private long _since;
	private RealTimeSince _proof;
	private float _secondsToWarm = ShortestWarming;
	private int _proofsAtOnce = 1;
	private bool _isImmediate;
	private bool _hasCommands;

	public PlanQueue Queue { get; }
	public bool IsWaiting => _needed.Count > 0 || _cold.Count > ColdLimit;

	public PlanPlayer( PlanQueue queue )
	{
		Queue = queue;
		AddBatches( queue.StoredBatches );
		_heap = new GpuBuffer<uint>( Renderer.HeapWords, GpuBuffer.UsageFlags.Structured | GpuBuffer.UsageFlags.Index | GpuBuffer.UsageFlags.IndirectDrawArguments, "switch_heap" );
		_heap.SetData<uint>( new uint[FramePlan.ArgumentWords * 2], Renderer.EmptyArguments );
		_attributes.Set( "Heap", _heap );
		_nothing.SetData( new GpuBuffer.IndirectDispatchArguments[1] );
		_scene = new Scene();
		using ( _scene.Push() )
		{
			_camera = new GameObject().AddComponent<CameraComponent>();
			_camera.AddCommandList( _list, Stage.AfterOpaque, 0 );
		}
	}

	public void Dispose()
	{
		_scene.Destroy();
		foreach ( HostImage image in _images )
			image.Release();
		foreach ( RenderTarget target in _warmingTargets.Values )
		{
			target.ColorTarget.Dispose();
			target.DepthTarget?.Dispose();
		}

		_output.Dispose();
		_heap.Dispose();
		_nothing.Dispose();
		_bitmap.Dispose();
	}

	public bool Play( Texture output, PlanScope scope )
	{
		bool isPlayed = false;
		_files.Play = ++_plays;
		_since = Stopwatch.GetTimestamp();
		_files.Update();
		FinishShaders();
		while ( (_files.CanPlay || scope == PlanScope.All) && Queue.TryPeek( scope, out FramePlan plan ) && (_nextStep > 0 || Prepare( plan ) || scope == PlanScope.All) )
		{
			if ( _nextStep == 0 )
				Upload( plan );
			if ( !TryFinish( plan, output, scope == PlanScope.All ) )
				break;

			foreach ( HostImage image in plan.Retired )
				_retired.Enqueue( (_plays, image) );
			Queue.Complete( plan );
			isPlayed = true;
		}

		if ( _files.CanWarm )
			Warm();
		ReleaseRetired();
		return isPlayed;
	}

	private void Run()
	{
		_list.ClearRenderTarget();
		if ( _isImmediate )
			_camera.RenderToBitmap( _bitmap, false );
		else
			_camera.RenderToTexture( _output );
		_isImmediate = false;
		_hasCommands = false;
		_copied.Clear();
		_list.Reset();
	}

	private void FinishShaders()
	{
		long deadline = GetDeadline( _since, FinishMilliseconds );
		for ( int i = _batches.Count - 1; i >= 0; i-- )
		{
			if ( !_batches[i].TryFinish( _retries, deadline ) )
				continue;

			Expect( _batches[i].Pipelines );
			_batches.RemoveAt( i );
		}

		_batches.AddRange( _retries );
		_retries.Clear();
		if ( _waiting.Count == 0 || !_batches.All( batch => batch.IsFinished ) )
			return;

		int next = _needed.Count == 0 ? 0 : Math.Max( _waiting.FindIndex( pipelines => pipelines.Any( _needed.Contains ) ), 0 );
		_batches.Add( new ShaderBatch( _waiting[next], _files ) );
		_waiting.RemoveAt( next );
	}

	private void Expect( ReadOnlySpan<Pipeline> pipelines )
	{
		foreach ( Pipeline pipeline in pipelines )
		{
			if ( pipeline.Compute is not null )
				_stored.Enqueue( new Variant( pipeline, default ) );
			if ( pipeline.Material is null )
				continue;

			foreach ( PipelineTarget target in pipeline.StoredTargets )
				_stored.Enqueue( new Variant( pipeline, target ) );
		}
	}

	private void AddBatches( List<Pipeline[]> batches )
	{
		_waiting.AddRange( batches );
		batches.Clear();
	}

	private bool Prepare( FramePlan plan )
	{
		AddBatches( plan.Batches );
		FindSources( plan );
		FindNeeded( plan );
		FinishShaders();
		foreach ( ImageCreation creation in plan.Creations )
		{
			if ( !creation.Task.IsCompleted )
				return false;
		}

		if ( _needed.Count > 0 )
			return false;

		FindCold( plan );
		return _cold.Count <= ColdLimit;
	}

	private void FindSources( FramePlan plan )
	{
		_sources.Clear();
		bool isKept = false;
		for ( int i = plan.Steps.Length - 1; i >= 0; i-- )
		{
			ref readonly PlanStep step = ref plan.Steps[i];
			if ( step.Kind == PlanStepKind.Draw )
				isKept = IsKept( step );
			else if ( isKept && step.Kind == PlanStepKind.Sample )
				_sources.Add( step.Color );
			else if ( isKept && step.Kind is PlanStepKind.Copy or PlanStepKind.CopySlice )
				_sources.Add( step.Source );
		}
	}

	private void FindCold( FramePlan plan )
	{
		_cold.Clear();
		foreach ( ref readonly PlanStep step in plan.Steps )
		{
			bool isDrawn = step.Kind == PlanStepKind.Draw && step.Pipeline.Material is not null && IsKept( step );
			bool isDispatched = step.Kind == PlanStepKind.Dispatch && step.Pipeline.Compute is not null;
			if ( !isDrawn && !isDispatched )
				continue;

			Variant variant = GetVariant( step );
			if ( !_ready.Contains( variant ) )
				_cold.Add( variant );
		}
	}

	private static Variant GetVariant( in PlanStep step )
		=> new( step.Pipeline, step.Pipeline.IsCompute
			? default
			: new PipelineTarget( step.Color.Format, step.Depth?.Format ?? ImageFormat.None, step.AreLines, step.Color.Samples.HostCount ) );

	private void FindNeeded( FramePlan plan )
	{
		_needed.Clear();
		if ( _waiting.Count == 0 && _batches.Count == 0 )
			return;

		foreach ( ref readonly PlanStep step in plan.Steps )
		{
			if ( step.Pipeline is { IsReady: false } && (step.Kind != PlanStepKind.Draw || IsKept( step )) )
				_needed.Add( step.Pipeline );
		}
	}

	private bool IsKept( in PlanStep step )
		=> !step.Color.IsRedrawn || _sources.Contains( step.Color ) || step.Depth is not null && (!step.Depth.IsRedrawn || _sources.Contains( step.Depth ));

	private void Upload( FramePlan plan )
	{
		foreach ( ImageCreation creation in plan.Creations )
		{
			creation.Task.Wait();
			_images.Add( creation.Image );
		}

		foreach ( ImagePatch patch in plan.Images )
			plan.Words[patch.At] = (uint)(patch.Image.Index + (patch.IsEncoded ? 1 : 0));

		foreach ( SamplerPatch patch in plan.Samplers )
		{
			if ( patch.Sampler.Index < 0 )
				patch.Sampler.Index = patch.Sampler.Descriptor.Create().Index;
			plan.Words[patch.At] |= (uint)patch.Sampler.Index;
		}

		_heap.SetData<uint>( plan.Words.AsSpan( 0, plan.Count ), plan.Start );
		foreach ( HeapCopy copy in plan.Copies )
			_heap.SetData<uint>( plan.Words.AsSpan( copy.Source, copy.Count ), copy.Target );
	}

	private void ReleaseRetired()
	{
		long deadline = GetDeadline( Stopwatch.GetTimestamp(), ReleaseMilliseconds );
		while ( _retired.TryPeek( out (int Play, HostImage Image) retired ) && retired.Play + RetireDelay < _plays && Stopwatch.GetTimestamp() < deadline )
			Release( _retired.Dequeue().Image );
	}

	private static long GetDeadline( long start, double milliseconds ) => start + (long)(milliseconds / 1000 * Stopwatch.Frequency);

	private void Release( HostImage image )
	{
		if ( image is RenderSurface )
		{
			foreach ( (HostImage Color, HostImage Depth) key in _targets.Keys.Where( key => key.Item1 == image || key.Item2 == image ).ToArray() )
				_targets.Remove( key );
		}

		_images.Remove( image );
		image.Release();
	}

	private RenderTarget GetTarget( RenderSurface color, RenderSurface depth )
	{
		if ( !_targets.TryGetValue( (color, depth), out RenderTarget target ) )
			_targets[(color, depth)] = target = RenderTarget.From( color.Host, depth?.Host );
		return target;
	}

	private bool TryFinish( FramePlan plan, Texture output, bool isUrgent )
	{
		int stepsAtOnce = plan.Creations.Count > ManyCreations ? FewSteps : StepsAtOnce;
		while ( _nextStep < plan.Steps.Length )
		{
			int end = Math.Min( _nextStep + stepsAtOnce, plan.Steps.Length );
			Record( plan, plan.Steps[_nextStep..end], output );
			Run();
			_nextStep = end;
			if ( !isUrgent && Stopwatch.GetElapsedTime( _since ).TotalMilliseconds > PlayMilliseconds )
				break;
		}

		if ( _nextStep < plan.Steps.Length )
			return false;

		_nextStep = 0;
		return true;
	}

	private void Record( FramePlan plan, ReadOnlySpan<PlanStep> steps, Texture output )
	{
		RenderTarget bound = null;
		RenderTarget screen = null;
		foreach ( ref readonly PlanStep step in steps )
		{
			switch ( step.Kind )
			{
				case PlanStepKind.ClearColor:
					_list.Clear( step.Color.Host, new Color( step.Value.x, step.Value.y, step.Value.z, step.Value.w ) );
					_hasCommands = true;
					break;
				case PlanStepKind.Sample:
					_list.ClearRenderTarget();
					bound = null;
					_list.ResourceBarrierTransition( step.Color.Host, Readable );
					_hasCommands = true;
					break;
				case PlanStepKind.Copy:
					bound = null;
					Copy( step );
					break;
				case PlanStepKind.CopySlice:
					bound = null;
					CopySlice( step );
					break;
				case PlanStepKind.CopyWords or PlanStepKind.PatchWords:
					bound = null;
					CopyWords( step );
					break;
				case PlanStepKind.Dispatch:
					bound = null;
					Dispatch( step );
					break;
				default:
					bool isPresent = step.Kind == PlanStepKind.Present;
					if ( isPresent && output is null )
						break;

					RenderTarget target = isPresent ? screen ??= RenderTarget.From( output ) : GetTarget( step.Color, step.Depth );
					if ( target != bound )
						_list.SetRenderTarget( target );
					bound = target;
					step.Color?.Play( plan.Number );
					step.Depth?.Play( plan.Number );
					Draw( plan, step, target );
					break;
			}
		}
	}

	private void Copy( in PlanStep step )
	{
		if ( _hasCommands )
			Run();
		if ( _copied.Add( step.Source ) )
			_list.ResourceBarrierTransition( step.Source.Host, Readable );
		if ( _copied.Add( step.Target ) )
			_list.ResourceBarrierTransition( step.Target.Host, Readable );
		Graphics.CopyTexture( step.Source.Host, step.Target.Host, 0, 0, step.Level, step.Layer );
	}

	private void CopySlice( in PlanStep step )
	{
		const int Plane = 0;
		const int Planes = 1;
		const int Volume = 2;

		RenderSurface source = (RenderSurface)step.Source;
		int shape = (step.Target as TextureImage)?.Shape switch
		{
			TextureShape.LineArray or TextureShape.PlaneArray or TextureShape.Cube or TextureShape.CubeArray => Planes,
			TextureShape.Volume or TextureShape.VolumeArray => Volume,
			_ => Plane,
		};
		int width = Math.Max( step.Target.Width >> step.Level, 1 );
		int height = Math.Max( step.Target.Height >> step.Level, 1 );
		_list.ClearRenderTarget();
		_list.ResourceBarrierTransition( source.Host, Readable );
		_list.ResourceBarrierTransition( step.Target.Host, ResourceState.UnorderedAccess );
		_list.Attributes.Set( source.Samples.Count > 1 ? "Samples" : "Source", source.Host );
		_list.Attributes.Set( "uSamples", source.Samples.CountBits );
		_list.Attributes.Set( "uHostSamples", source.Samples.HostCount );
		_list.Attributes.Set( shape == Volume ? "Volume" : shape == Planes ? "Planes" : "Plane", step.Target.Host, shape == Volume ? -1 : step.Level );
		_list.Attributes.Set( "uShape", shape );
		_list.Attributes.Set( "uSlice", step.Layer );
		_list.Attributes.Set( "uWidth", width );
		_list.Attributes.Set( "uHeight", height );
		_list.DispatchCompute( _slice, width, height, 1 );
		_list.ResourceBarrierTransition( step.Target.Host, Readable );
		_hasCommands = true;
	}

	private void CopyWords( in PlanStep step )
	{
		_list.Attributes.Set( "uSource", HeapPlace.Split( step.First ) );
		_list.Attributes.Set( "uTarget", HeapPlace.Split( step.Place ) );
		_list.Attributes.Set( "uCount", step.Count );
		_list.Attributes.Set( "uHasPlaces", step.Kind == PlanStepKind.PatchWords ? 1 : 0 );
		Dispatch( _words, new Vector3Int( step.Count, 1, 1 ) );
	}

	private void Dispatch( in PlanStep step )
	{
		if ( step.Pipeline.Compute is not { } compute )
			return;

		step.Pipeline.File.LastPlay = _plays;
		Prove( GetVariant( step ) );
		_list.Attributes.Set( "uRecord", HeapPlace.Split( step.First ) );
		Dispatch( compute, step.Threads );
	}

	private void Dispatch( ComputeShader compute, Vector3Int threads )
	{
		_list.ClearRenderTarget();
		_list.UavBarrier( _heap );
		_list.Attributes.Set( "Heap", _heap );
		_list.DispatchCompute( compute, threads.x, threads.y, threads.z );
		_list.UavBarrier( _heap );
		_hasCommands = true;
	}

	private void Draw( FramePlan plan, in PlanStep step, RenderTarget target )
	{
		if ( step.Pipeline.Material is null )
			return;

		step.Pipeline.File.LastPlay = _plays;
		_hasCommands = true;
		if ( step.Kind == PlanStepKind.Present )
			_isImmediate |= _proven.Add( step.Pipeline );
		else if ( IsKept( step ) )
			Prove( GetVariant( step ) );

		Graphics.PrimitiveType primitive = step.AreLines ? Graphics.PrimitiveType.Lines : Graphics.PrimitiveType.Triangles;
		uint first = (uint)(plan.FirstArgument + step.First);
		uint stride = FramePlan.ArgumentWords * sizeof( uint );
		_list.DrawIndexedInstancedIndirect( _heap, step.Pipeline.Material, _heap, first, _attributes, primitive, (uint)step.Count, stride );
	}

	private void Prove( Variant variant )
	{
		_isImmediate |= _ready.Add( variant );
	}

	private void Warm()
	{
		StartWarming();
		if ( _proof > ProofInterval && TryProve() )
			return;

		foreach ( Warming warming in _warming )
		{
			if ( warming.Draws == DrawsToStart )
				continue;

			UseOnce( warming.Variant );
			warming.Draws++;
		}

		if ( _hasCommands )
			Run();
	}

	private bool TryProve()
	{
		int proofs = 0;
		int kept = 0;
		bool isHeldUp = _cold.Count > ColdLimit;
		for ( int i = 0; i < _warming.Count; i++ )
		{
			Warming warming = _warming[i];
			Variant variant = warming.Variant;
			if ( _ready.Contains( variant ) )
				continue;

			bool isCold = _cold.Contains( variant );
			if ( proofs == _proofsAtOnce || isHeldUp && !isCold || warming.Age < (isCold ? ShortestWarming : _secondsToWarm) )
			{
				_warming[kept++] = warming;
				continue;
			}

			UseOnce( variant );
			Prove( variant );
			proofs++;
		}

		_warming.RemoveRange( kept, _warming.Count - kept );
		if ( proofs == 0 )
			return false;

		long start = Stopwatch.GetTimestamp();
		Run();
		_proof = 0f;
		bool isEarly = Stopwatch.GetElapsedTime( start ).TotalMilliseconds > ProofMilliseconds;
		_proofsAtOnce = isEarly ? 1 : Math.Min( _proofsAtOnce * 2, WarmingLimit );
		_secondsToWarm = isEarly ? Math.Min( _secondsToWarm * 2f, LongestWarming ) : Math.Max( _secondsToWarm * WarmingDecay, ShortestWarming );
		return true;
	}

	private void StartWarming()
	{
		int starts = 0;
		foreach ( Variant variant in _cold )
		{
			if ( starts < StartsAtOnce && TryStart( variant ) )
				starts++;
		}

		while ( starts == 0 && _warming.Count < WarmingLimit && _stored.TryDequeue( out Variant variant ) )
		{
			if ( TryStart( variant ) )
				starts++;
		}
	}

	private bool TryStart( Variant variant )
	{
		if ( _ready.Contains( variant ) || !_started.Add( variant ) )
			return false;

		_warming.Add( new Warming( variant ) );
		return true;
	}

	private void UseOnce( in Variant variant )
	{
		variant.Pipeline.File.LastWarming = _plays;
		if ( variant.Pipeline.Compute is { } compute )
		{
			_list.ClearRenderTarget();
			_list.Attributes.Set( "Heap", _heap );
			_list.ResourceBarrierTransition( _nothing, ResourceState.IndirectArgument );
			_list.DispatchComputeIndirect( compute, _nothing );
			_hasCommands = true;
			return;
		}

		Graphics.PrimitiveType primitive = variant.Target.AreLines ? Graphics.PrimitiveType.Lines : Graphics.PrimitiveType.Triangles;
		_list.SetRenderTarget( GetWarmingTarget( variant.Target ) );
		_list.DrawIndexedInstancedIndirect( _heap, variant.Pipeline.Material, _heap, EmptyArgument, _attributes, primitive, 1, FramePlan.ArgumentWords * sizeof( uint ) );
		_hasCommands = true;
	}

	private RenderTarget GetWarmingTarget( in PipelineTarget kind )
	{
		if ( _warmingTargets.TryGetValue( (kind.Color, kind.Depth, kind.Samples), out RenderTarget target ) )
			return target;

		Texture color = CreateWarmingTexture( kind.Color, kind.Samples );
		Texture depth = kind.Depth == ImageFormat.None ? null : CreateWarmingTexture( kind.Depth, kind.Samples );
		return _warmingTargets[(kind.Color, kind.Depth, kind.Samples)] = RenderTarget.From( color, depth );
	}

	private static Texture CreateWarmingTexture( ImageFormat format, int samples )
		=> Texture.CreateRenderTarget()
			.WithSize( WarmingSize, WarmingSize )
			.WithFormat( format )
			.WithMSAA( SampleGrid.GetAmount( samples ) )
			.WithUAVBinding( false )
			.Create( $"switch_warm_{format}_{samples}" );
}
