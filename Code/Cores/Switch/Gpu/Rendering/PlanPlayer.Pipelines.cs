using System.Diagnostics;
using Sandbox.Rendering;

namespace Emulotl.Switch;

public sealed partial class PlanPlayer
{
	private sealed class Warming( PipelineVariant variant )
	{
		public readonly PipelineVariant Variant = variant;
		public int Draws;
		public RealTimeSince Age = 0f;
	}

	private const int DrawsToStart = 3;
	private const int StartsAtOnce = 4;
	private const int UrgentStartsAtOnce = 16;
	private const float ShortestWarming = 0.5f;
	private const float LongestWarming = 8f;
	private const float WarmingDecay = 0.95f;
	private const double ProofMilliseconds = 8;
	private const float ProofInterval = 0.1f;
	private const int WarmingLimit = 128;
	private const float MergeSeconds = 30f;
	private const long HeldCost = 1L << 48;

	private readonly HashSet<PipelineVariant> _ready = new();
	private readonly HashSet<ShaderParts> _readyParts = new();
	private readonly HashSet<PipelineVariant> _started = new();
	private readonly List<Warming> _warming = new();
	private readonly Queue<PipelineVariant> _stored = new();
	private readonly List<PipelineVariant> _new = new();
	private readonly Dictionary<ShaderParts, PipelineVariant> _cold = new();
	private readonly Dictionary<(ImageFormat, ImageFormat, int), RenderTarget> _warmingTargets = new();
	private readonly List<ProgramBatch> _waiting;
	private readonly HashSet<ShaderProgram> _needed = new();
	private readonly Dictionary<RenderSurface, int> _drawCounts = new();
	private readonly List<ShaderBatch> _batches = new();
	private readonly List<ShaderBatch> _retries = new();
	private ShaderBatch _merge;
	private RealTimeUntil? _mergeEnd;
	private RealTimeSince _proof;
	private float _secondsToWarm = ShortestWarming;
	private int _proofsAtOnce = 1;
	private long _countedPlan;

	private void FinishShaders()
	{
		for ( int i = _batches.Count - 1; i >= 0; i-- )
		{
			ShaderBatch batch = _batches[i];
			if ( !batch.IsFinished )
				continue;

			batch.Finish( _retries );
			if ( batch.IsCompiled )
				AddStored( batch.Variants );
			_batches.RemoveAt( i );
		}

		_batches.AddRange( _retries );
		_retries.Clear();
	}

	private void MergeShaders()
	{
		if ( _merge is { IsFinished: true } )
		{
			if ( _merge.IsCompiled )
				Queue.AddMerged();
			else
				Queue.Merges.Clear();
			_merge = null;
		}

		if ( _merge is not null || _batches.Count + _waiting.Count + _stored.Count + _warming.Count > 0 )
			return;

		_mergeEnd ??= MergeSeconds;
		if ( !_mergeEnd.Value && Queue.Merges.TryDequeue( out ProgramBatch next ) )
			_merge = new ShaderBatch( next, _files );
	}

	private void AddStored( PipelineVariant[] variants )
	{
		foreach ( PipelineVariant variant in variants )
			_stored.Enqueue( variant );
	}

	private void StartShaders()
	{
		int place = 0;
		while ( Queue.NewBatches.TryDequeue( out ProgramBatch batch ) )
		{
			_new.AddRange( batch.Variants );
			if ( batch.Programs is [{ IsInterpreter: true }] )
				_batches.Add( new ShaderBatch( batch, _files ) );
			else if ( batch.Programs.Length > 0 )
				_waiting.Insert( place++, batch );
		}

		Queue.IsBacklogged = _waiting.Count > 0;
		if ( _batches.Count > 0 || _waiting.Count == 0 )
			return;

		ProgramBatch next = _waiting.MaxBy( batch => batch.Programs.Sum( program => program.GetCost( Queue.PlayedFrame ) ) );
		_batches.Add( new ShaderBatch( next, _files ) );
		_waiting.Remove( next );
	}

	private void FindCold( FramePlan plan )
	{
		_cold.Clear();
		foreach ( ref readonly PlanStep step in plan.Steps )
		{
			if ( !NeedsPipeline( step ) || Choose( step ) is not { Program.File: not null } pipeline )
				continue;

			PipelineVariant variant = GetVariant( step, pipeline );
			ShaderParts parts = GetParts( variant );
			if ( !_readyParts.Contains( parts ) )
				_cold.TryAdd( parts, variant );
		}
	}

	private void FindNeeded( FramePlan plan )
	{
		_needed.Clear();
		_drawCounts.Clear();
		if ( _waiting.Count == 0 && _batches.Count == 0 && Queue.NewBatches.IsEmpty && !Queue.IsHolding )
			return;

		Queue.PlayedFrame = plan.Frame;
		bool isNew = _countedPlan != plan.Number;
		_countedPlan = plan.Number;
		foreach ( ref readonly PlanStep step in plan.Steps )
		{
			if ( step.Kind == PlanStepKind.Draw )
				_drawCounts[step.Color] = _drawCounts.GetValueOrDefault( step.Color ) + step.Count;
		}

		foreach ( ref readonly PlanStep step in plan.Steps )
		{
			if ( !NeedsPipeline( step ) || step.Pipeline.Program is not { IsReady: false } program )
				continue;

			Pipeline chosen = Choose( step );
			if ( isNew && chosen != step.Pipeline )
				program.AddCost( plan.Frame, EstimateCost( step ) );
			if ( !chosen.Program.IsReady && _needed.Add( chosen.Program ) && isNew )
				chosen.Program.AddCost( plan.Frame, HeldCost );
		}
	}

	private long EstimateCost( in PlanStep step )
	{
		ShaderProgram program = step.Pipeline.Program;
		return program.IsCompute
			? (long)program.Compute.Length * step.Threads.x * step.Threads.y * step.Threads.z
			: (long)program.Pixel.Length * step.Color.Width * step.Color.Height * step.Count / _drawCounts[step.Color];
	}

	private void Prove( in PipelineVariant variant )
	{
		_isImmediate |= _ready.Add( variant );
		_readyParts.Add( GetParts( variant ) );
		variant.Pipeline.IsProven = true;
	}

	private void Warm()
	{
		StartWarming();
		if ( (_cold.Count > 0 || _proof > ProofInterval) && TryProve() )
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
		long start = 0;
		bool isHeldUp = _cold.Count > 0;
		for ( int i = 0; i < _warming.Count; i++ )
		{
			Warming warming = _warming[i];
			PipelineVariant variant = warming.Variant;
			if ( _ready.Contains( variant ) )
				continue;

			bool isWarm = isHeldUp ? warming.Draws > 0 && _cold.ContainsValue( variant ) : warming.Age >= _secondsToWarm;
			if ( proofs == _proofsAtOnce || !isWarm )
			{
				_warming[kept++] = warming;
				continue;
			}

			if ( proofs++ == 0 )
				start = WaitForGpu();
			UseOnce( variant );
			Prove( variant );
		}

		_warming.RemoveRange( kept, _warming.Count - kept );
		if ( proofs == 0 )
			return false;

		Run();
		_proof = 0f;
		bool isEarly = Stopwatch.GetElapsedTime( start ).TotalMilliseconds > ProofMilliseconds;
		_proofsAtOnce = isEarly ? 1 : Math.Min( _proofsAtOnce * 2, WarmingLimit );
		if ( !isHeldUp )
			_secondsToWarm = isEarly ? Math.Min( _secondsToWarm * 2f, LongestWarming ) : Math.Max( _secondsToWarm * WarmingDecay, ShortestWarming );
		return true;
	}

	private long WaitForGpu()
	{
		_isImmediate = true;
		Run();
		return Stopwatch.GetTimestamp();
	}

	private void StartWarming()
	{
		int starts = 0;
		foreach ( PipelineVariant variant in _cold.Values )
		{
			if ( TryStart( variant ) )
				starts++;
		}

		for ( int i = 0; i < _new.Count && starts < UrgentStartsAtOnce; i++ )
		{
			if ( !_new[i].Pipeline.Program.IsReady )
				continue;

			if ( TryStart( _new[i] ) )
				starts++;
			_new.RemoveAt( i-- );
		}

		while ( starts < StartsAtOnce && _warming.Count < WarmingLimit && _stored.TryDequeue( out PipelineVariant variant ) )
		{
			if ( TryStart( variant ) )
				starts++;
		}
	}

	private bool TryStart( in PipelineVariant variant )
	{
		if ( variant.Pipeline.Program.File is null || _ready.Contains( variant ) || !_started.Add( variant ) )
			return false;

		_warming.Add( new Warming( variant ) );
		return true;
	}

	private void UseOnce( in PipelineVariant variant )
	{
		variant.Pipeline.Program.File.LastWarming = _plays;
		if ( variant.Pipeline.Program.Shader is { } compute )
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
		_list.DrawIndexedInstancedIndirect( _heap, variant.Pipeline.GetMaterial(), _heap, EmptyArgument, _attributes, primitive, 1, FramePlan.ArgumentWords * sizeof( uint ) );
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
