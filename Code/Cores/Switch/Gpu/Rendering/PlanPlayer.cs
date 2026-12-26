using System.Diagnostics;
using Sandbox.Rendering;

namespace Emulotl.Switch;

public sealed partial class PlanPlayer
{
	private readonly record struct ShaderParts( ShaderProgram Program, uint Raster, int Samples );

	private const int RetireDelay = 4;
	private const int WarmingSize = 8;
	private const int BitmapSize = 8;
	private const int StepsAtOnce = 256;
	private const int FewSteps = 32;
	private const int ManyCreations = 256;
	private const double PlayMilliseconds = 10;
	private const double ReleaseMilliseconds = 1;
	private const uint EmptyArgument = (Renderer.EmptyArguments + FramePlan.ArgumentWords - 1) / FramePlan.ArgumentWords;
	private const ResourceState Readable = ResourceState.PixelShaderResource | ResourceState.NonPixelShaderResource;

	private readonly CommandList _list = new( "switch_frame" );
	private readonly ComputeShader _slice = new( "shaders/switch_slice.shader" );
	private readonly ComputeShader _words = new( "shaders/switch_words.shader" );
	private readonly HashSet<Pipeline> _presented = new();
	private readonly HashSet<HostImage> _images = new();
	private readonly HashSet<HostImage> _copied = new();
	private readonly RenderAttributes _attributes = new();
	private readonly Dictionary<(HostImage, HostImage), RenderTarget> _targets = new();
	private readonly ShaderFiles _files = new();
	private readonly Queue<(int Play, HostImage Image)> _retired = new();
	private readonly Bitmap _bitmap = new( BitmapSize, BitmapSize );
	private readonly Texture _output = Texture.CreateRenderTarget()
		.WithSize( WarmingSize, WarmingSize )
		.WithFormat( ImageFormat.RGBA8888 )
		.WithUAVBinding( false )
		.Create( "switch_view" );
	private readonly GpuBuffer<uint> _heap;
	private readonly GpuBuffer<uint> _samples = new( PlanQueue.PlanCount * SampleCounter.Capacity, GpuBuffer.UsageFlags.Structured, "switch_samples" );
	private readonly GpuBuffer<GpuBuffer.IndirectDispatchArguments> _nothing = new( 1, GpuBuffer.UsageFlags.IndirectDrawArguments, "switch_nothing" );
	private readonly Scene _scene;
	private readonly CameraComponent _camera;
	private readonly uint[] _noSamples = new uint[SampleCounter.Capacity];
	private int _plays;
	private int _nextStep;
	private long _since;
	private long _renderTicks;
	private bool _isImmediate;
	private bool _hasCommands;
	private bool _hasPresented;

	public PlanQueue Queue { get; }
	public bool IsWaiting => !_hasPresented && (_needed.Count > 0 || _cold.Count > 0);

	public PlanPlayer( PlanQueue queue )
	{
		Queue = queue;
		_waiting = [.. queue.StoredBatches];
		queue.StoredBatches.Clear();
		_heap = new GpuBuffer<uint>( Renderer.HeapWords, GpuBuffer.UsageFlags.Structured | GpuBuffer.UsageFlags.Index | GpuBuffer.UsageFlags.IndirectDrawArguments, "switch_heap" );
		_heap.SetData<uint>( new uint[FramePlan.ArgumentWords * 2], Renderer.EmptyArguments );
		_heap.SetData<uint>( new uint[1], Renderer.ZeroWord );
		_attributes.Set( "Heap", _heap );
		_attributes.Set( SampleCounter.Buffer, _samples );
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
		_samples.Dispose();
		_nothing.Dispose();
		_bitmap.Dispose();
	}

	public bool Play( Texture output, PlanScope scope )
	{
		bool isPlayed = false;
		bool isGpuBusy = _renderTicks > PlayMilliseconds / 1000 * Stopwatch.Frequency;
		_renderTicks = 0;
		_files.Play = ++_plays;
		_since = Stopwatch.GetTimestamp();
		_files.Update();
		FinishShaders();
		StartShaders();
		MergeShaders();
		while ( (_files.CanPlay || scope == PlanScope.All) && Queue.TryPeek( scope, out FramePlan plan ) && (_nextStep > 0 || Prepare( plan ) || scope == PlanScope.All) )
		{
			if ( isPlayed && isGpuBusy && scope == PlanScope.Taken )
				break;
			if ( _nextStep == 0 )
				Upload( plan );
			if ( !TryFinish( plan, output, scope == PlanScope.All ) )
				break;

			foreach ( SurfaceRead read in plan.Reads )
				read.Run();
			ReadSamples( plan );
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

	private void ReadSamples( FramePlan plan )
	{
		if ( plan.Tests.Count == 0 )
			return;

		long number = plan.Number;
		SampleTest[] tests = [.. plan.Tests];
		_samples.GetDataAsync<uint>( counts => Queue.Samples.Take( number, tests, counts ), GetFirstSample( plan ), plan.SampleSlots );
	}

	private static int GetFirstSample( FramePlan plan ) => plan.Start / FramePlan.Capacity * SampleCounter.Capacity;

	private void Run()
	{
		long start = Stopwatch.GetTimestamp();
		_list.ClearRenderTarget();
		if ( _isImmediate )
			_camera.RenderToBitmap( _bitmap, false );
		else
			_camera.RenderToTexture( _output );
		_renderTicks += Stopwatch.GetTimestamp() - start;
		_isImmediate = false;
		_hasCommands = false;
		_copied.Clear();
		_list.Reset();
	}

	private bool Prepare( FramePlan plan )
	{
		FindNeeded( plan );
		foreach ( ImageCreation creation in plan.Creations )
		{
			if ( !creation.Task.IsCompleted )
				return false;
		}

		FindCold( plan );
		return _needed.Count == 0 && _cold.Count == 0;
	}

	private static bool NeedsPipeline( in PlanStep step ) => step.Kind is PlanStepKind.Draw or PlanStepKind.Dispatch;

	private Pipeline Choose( in PlanStep step )
	{
		if ( step.Interpreter is not { } interpreter || _readyParts.Contains( GetParts( GetVariant( step, step.Pipeline ) ) ) )
			return step.Pipeline;

		bool isInterpreted = interpreter.Program.File is not null || !interpreter.Program.IsReady && step.Pipeline.Program.File is null;
		return isInterpreted ? interpreter : step.Pipeline;
	}

	private static PipelineVariant GetVariant( in PlanStep step, Pipeline pipeline )
		=> new( pipeline, pipeline.Program.IsCompute
			? default
			: new PipelineTarget( step.Color.Format, step.Depth?.Format ?? ImageFormat.None, step.AreLines, step.Color.Samples.HostCount ) );

	private static ShaderParts GetParts( in PipelineVariant variant )
		=> new( variant.Pipeline.Program, variant.Pipeline.Settings.ShaderRaster, variant.Target.Samples );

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

		if ( plan.SampleSlots > 0 )
			_samples.SetData<uint>( _noSamples.AsSpan( 0, plan.SampleSlots ), GetFirstSample( plan ) );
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
				case PlanStepKind.BindImage:
					bound = null;
					BindImage( step.Target.Host );
					break;
				case PlanStepKind.CopyWords or PlanStepKind.PatchWords:
					bound = null;
					CopyWords( step, step.Place );
					break;
				case PlanStepKind.CountInstances:
					bound = null;
					CopyWords( step, plan.FirstArgument * FramePlan.ArgumentWords );
					break;
				case PlanStepKind.CopyEach:
					bound = null;
					CopyWords( step, 0 );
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

	private void BindImage( Texture image )
	{
		_list.ClearRenderTarget();
		_list.ResourceBarrierTransition( image, ResourceState.UnorderedAccess );
		_list.Attributes.Set( ShaderSource.Image, image );
		_hasCommands = true;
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
		bool isImage = source.Format == ImageFormat.R32_UINT;
		_list.Attributes.Set( isImage ? ShaderSource.Image : source.Samples.Count > 1 ? "Samples" : "Source", source.Host );
		_list.Attributes.Set( "uIsImage", isImage ? 1 : 0 );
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

	private void CopyWords( in PlanStep step, int target )
	{
		_list.Attributes.Set( "uSource", HeapPlace.Split( step.First ) );
		_list.Attributes.Set( "uTarget", HeapPlace.Split( target ) );
		_list.Attributes.Set( "uCount", step.Count );
		_list.Attributes.Set( "uHasTargets", step.Kind == PlanStepKind.CopyWords ? 0 : 1 );
		_list.Attributes.Set( "uHasSources", step.Kind is PlanStepKind.CountInstances or PlanStepKind.CopyEach ? 1 : 0 );
		Dispatch( _words, new Vector3Int( step.Count, 1, 1 ) );
	}

	private void Dispatch( in PlanStep step )
	{
		Pipeline pipeline = Choose( step );
		if ( pipeline.Program.Shader is not { } compute )
			return;

		pipeline.Program.File.LastPlay = _plays;
		Prove( GetVariant( step, pipeline ) );
		_list.Attributes.Set( "uRecord", HeapPlace.Split( step.First ) );
		Vector3Int threads = step.Threads;
		if ( pipeline == step.Interpreter )
		{
			_list.Attributes.Set( "uCode", HeapPlace.Split( step.Place ) );
			_list.Attributes.Set( "uSize", step.Pipeline.Program.Size );
			_list.Attributes.Set( "uThreads", threads );
			threads = new Vector3Int( threads.x * threads.y * threads.z, 1, 1 );
		}

		Dispatch( compute, threads );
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
		Pipeline pipeline = step.Kind == PlanStepKind.Draw ? Choose( step ) : step.Pipeline;
		if ( pipeline.GetMaterial() is not { } material )
			return;

		pipeline.Program.File.LastPlay = _plays;
		_hasCommands = true;
		if ( step.Kind == PlanStepKind.Present )
		{
			_isImmediate |= _presented.Add( pipeline );
			_hasPresented = true;
		}
		else
			Prove( GetVariant( step, pipeline ) );

		Graphics.PrimitiveType primitive = step.AreLines ? Graphics.PrimitiveType.Lines : Graphics.PrimitiveType.Triangles;
		uint first = (uint)(plan.FirstArgument + step.First);
		uint stride = FramePlan.ArgumentWords * sizeof( uint );
		_list.DrawIndexedInstancedIndirect( _heap, material, _heap, first, _attributes, primitive, (uint)step.Count, stride );
	}
}
