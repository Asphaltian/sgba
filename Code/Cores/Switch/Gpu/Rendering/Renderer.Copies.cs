namespace Emulotl.Switch;

public sealed partial class Renderer
{
	private readonly record struct CopyArea( float Left, float Top, float Right, float Bottom );

	public bool TryBlit( GpuChannel channel, in Blit blit )
	{
		GpuMemory memory = channel.Memory;
		ulong from = GetSlice( blit.Source, out _ );
		ulong to = GetSlice( blit.Target, out BlockLayout layout );
		bool isSameFormat = blit.Source.Format == blit.Target.Format;
		CopyArea sourceArea = CreateArea( (int)(blit.SourceX >> 32), (int)(blit.SourceY >> 32),
			(int)(blit.StepX * blit.Width + uint.MaxValue >> 32), (int)(blit.StepY * blit.Height + uint.MaxValue >> 32) );
		CopyArea targetArea = CreateArea( blit.TargetX, blit.TargetY, blit.Width, blit.Height );
		Prepare();
		if ( _surfaces.Find( memory, from, blit.Source.Width, blit.Source.Height ) is { Kind.IsDepth: true } depth )
			return isSameFormat && TryCopyDepth( memory, depth, sourceArea, to, blit.Target.Width, blit.Target.Height, targetArea, layout );

		if ( !SurfaceFormat.TryGetColor( blit.Source.Format, out SurfaceFormat sourceKind ) || !SurfaceFormat.TryGetColor( blit.Target.Format, out SurfaceFormat targetKind ) )
			return false;
		if ( !TextureDescriptor.TryCreate( blit.Source, sourceKind, from, out TextureDescriptor descriptor ) )
			return false;

		HostImage source = _textures.Get( _plan, memory, descriptor, TextureShape.Plane );
		if ( _textures.Copies.Count > 0 )
			AddSteps( _textures.Copies );

		uint order = descriptor.Order << OrderShift;
		bool isEncoded = descriptor.IsEncoded;
		if ( source is RenderSurface surface )
		{
			if ( isSameFormat )
				sourceKind = targetKind = surface.Kind;
			order = IdentityOrder << OrderShift | (surface.Kind.IsLinearized && !sourceKind.IsLinearized ? FillSource.EncodeFlag : 0);
			isEncoded = sourceKind.IsLinearized && !surface.Kind.IsLinearized;
		}

		if ( GetCopyTarget( memory, to, blit.Target.Width, blit.Target.Height, targetKind, layout ) is not { } target )
			return false;

		AddCopy( memory, source, sourceArea, target, targetArea, order, isEncoded, blit.IsFiltered );
		if ( blit.Target.IsLinear )
			ReadBack( memory, target, layout );
		return true;
	}

	private void ReadBack( GpuMemory memory, RenderSurface surface, in BlockLayout layout )
	{
		if ( surface.Kind.IsReversed || surface.Kind.HostTexelSize != surface.Kind.TexelSize )
		{
			Report( $"Reading a picture of format {surface.Format} is not supported" );
			return;
		}

		SurfaceRead read = new( surface );
		_plan.Reads.Add( read );
		Submit();
		Queue.Wait( read );
		int rowSize = surface.Width * surface.Kind.TexelSize;
		for ( int y = 0; y < surface.Height; y++ )
			memory.Write( surface.Address + (ulong)layout.GetOffset( 0, y, 0 ), read.Pixels.AsSpan( y * rowSize, rowSize ) );

		Prepare();
		_surfaces.Touch( _plan, memory, surface );
	}

	public bool TryCopy( GpuMemory memory, ulong from, in Surface source, ulong to, in Surface target, int rowSize, int rows, bool isIdentity )
	{
		if ( !isIdentity || source.Layout.IsLinear || target.Layout.IsLinear )
			return false;

		from += (ulong)source.Layout.GetOffset( 0, 0, source.Z );
		to += (ulong)target.Layout.GetOffset( 0, 0, target.Z );
		if ( _surfaces.Find( memory, from, 1, source.Y + rows ) is not { } surface )
			return false;

		int size = surface.Kind.TexelSize;
		if ( (rowSize | source.X | target.X | target.Layout.Width) % size != 0 || (source.X + rowSize) / size > surface.Width )
			return false;

		int width = target.Layout.Width / size;
		CopyArea sourceArea = CreateArea( source.X / size, source.Y, rowSize / size, rows );
		CopyArea targetArea = CreateArea( target.X / size, target.Y, rowSize / size, rows );
		Prepare();
		if ( surface.Kind.IsDepth )
			return TryCopyDepth( memory, surface, sourceArea, to, width, target.Layout.Height, targetArea, target.Layout );
		if ( GetCopyTarget( memory, to, width, target.Layout.Height, surface.Kind, target.Layout ) is not { } copy )
			return false;

		AddCopy( memory, surface, sourceArea, copy, targetArea, IdentityOrder << OrderShift, false, false );
		return true;
	}

	private static CopyArea CreateArea( int left, int top, int width, int height ) => new( left, top, left + width, top + height );

	private static ulong GetSlice( in BlitSurface surface, out BlockLayout layout )
	{
		if ( !SurfaceFormat.TryGetColor( surface.Format, out SurfaceFormat kind ) )
			SurfaceFormat.TryGetDepth( surface.Format, out kind );
		layout = surface.IsLinear
			? new BlockLayout( surface.Pitch, surface.Height )
			: new BlockLayout( surface.Width * kind.TexelSize, surface.Height, surface.BlockHeightBits, surface.BlockDepthBits );
		return surface.Address + (ulong)layout.GetOffset( 0, 0, surface.Layer );
	}

	private RenderSurface GetCopyTarget( GpuMemory memory, ulong address, int width, int height, in SurfaceFormat kind, in BlockLayout layout )
	{
		if ( _surfaces.Find( memory, address, width, height ) is { } surface && surface.Kind == kind )
			return surface;

		return _surfaces.Get( _plan, memory, address, width, height, SampleGrid.Single, kind, (ulong)layout.SliceExtent );
	}

	private bool TryCopyDepth( GpuMemory memory, RenderSurface source, in CopyArea sourceArea, ulong to, int width, int height, in CopyArea targetArea, in BlockLayout layout )
	{
		CopyArea full = CreateArea( 0, 0, source.Width, source.Height );
		bool isWhole = sourceArea == full && targetArea == full && width == source.Width && height == source.Height;
		if ( !isWhole && source.Samples.Count > 1 )
			return false;
		if ( _surfaces.Get( _plan, memory, to, width, height, source.Samples, source.Kind, (ulong)layout.SliceExtent ) is not { } target || target == source )
			return false;

		LeaveTargets();
		if ( !isWhole )
		{
			ScaleDepth( source, sourceArea, target, targetArea );
			_surfaces.Touch( _plan, memory, target );
			return true;
		}

		ref PlanStep step = ref _plan.AddStep( PlanStepKind.Copy );
		step.Source = source;
		step.Target = target;
		_surfaces.Touch( _plan, memory, target );
		return true;
	}

	private void ScaleDepth( RenderSurface source, in CopyArea sourceArea, RenderSurface target, in CopyArea targetArea )
	{
		RenderSurface color = GetPlaceholder( target.Width, target.Height, SampleGrid.Single );
		int record = WriteCopy( Sample( source ), sourceArea, target, targetArea, 0, false, false );
		AddRectangle( PlanStepKind.Draw, _pipelines.DepthCopy, record, color, target );
		target.IsWritten = true;
		if ( !target.Kind.HasStencil )
			return;

		int empty = WriteFill( [0, 0, 0, 0], 0, ToClipSpace( targetArea, target.Width, target.Height ) );
		AddRectangle( PlanStepKind.Draw, _pipelines.Get( new FillState( 0, false, FillState.AllStencilBits, 0 ) ), empty, color, target );
		RenderSurface stencil = GetStencil( source );
		for ( int bit = 0; bit < FillSource.StencilBits; bit++ )
		{
			record = WriteCopy( stencil, sourceArea, target, targetArea, 0, false, false );
			_plan.Words[record + FillSource.StencilMask] = 1u << bit;
			AddRectangle( PlanStepKind.Draw, _pipelines.StencilCopies[bit], record, color, target );
		}
	}

	private void AddCopy( GpuMemory memory, HostImage source, in CopyArea sourceArea, RenderSurface target, in CopyArea targetArea, uint state, bool isEncoded, bool isFiltered )
	{
		LeaveTargets();
		if ( source is RenderSurface surface )
			source = surface == target ? GetSnapshot( surface ) : Sample( surface );

		int record = WriteCopy( source, sourceArea, target, targetArea, state, isEncoded, isFiltered );
		Span<uint> words = _plan.Words.AsSpan( record, FillSource.CopyWords );
		words[FillSource.Minimum] = ToBits( target.Kind.Range switch
		{
			OutputRange.Unsigned => 0f,
			OutputRange.Signed => -1f,
			_ => float.MinValue,
		} );
		words[FillSource.Maximum] = ToBits( target.Kind.Range == OutputRange.Full ? float.MaxValue : 1f );
		AddRectangle( PlanStepKind.Draw, _pipelines.Copy, record, target, null );
		target.IsWritten = true;
		_surfaces.Touch( _plan, memory, target );
	}

	private int WriteCopy( HostImage source, in CopyArea sourceArea, RenderSurface target, in CopyArea targetArea, uint state, bool isEncoded, bool isFiltered )
	{
		int record = _plan.Reserve( FillSource.CopyWords );
		WritePicture( record, source, sourceArea, state, isEncoded, isFiltered );
		CopyArea place = ToClipSpace( targetArea, target.Width, target.Height );
		Span<uint> words = _plan.Words.AsSpan( record, FillSource.CopyWords );
		words[FillSource.TargetLeft] = ToBits( place.Left );
		words[FillSource.TargetTop] = ToBits( place.Top );
		words[FillSource.TargetRight] = ToBits( place.Right );
		words[FillSource.TargetBottom] = ToBits( place.Bottom );
		return record;
	}

	private static CopyArea ToClipSpace( in CopyArea area, int width, int height )
		=> new( area.Left * 2f / width - 1f, 1f - area.Top * 2f / height, area.Right * 2f / width - 1f, 1f - area.Bottom * 2f / height );

	private void WritePicture( int record, HostImage source, in CopyArea area, uint state, bool isEncoded, bool isFiltered )
	{
		const uint ClampedEdges = 2 | 2 << 3 | 2 << 6;
		const uint Nearest = 1 | 1 << 4;
		const uint Linear = 2 | 2 << 4;

		Span<uint> words = _plan.Words.AsSpan( record, FillSource.PictureWords );
		words[FillSource.Sampler] = state;
		words[FillSource.SourceLeft] = ToBits( area.Left / source.Width );
		words[FillSource.SourceTop] = ToBits( area.Top / source.Height );
		words[FillSource.SourceRight] = ToBits( area.Right / source.Width );
		words[FillSource.SourceBottom] = ToBits( area.Bottom / source.Height );
		_plan.Images.Add( new ImagePatch( record + FillSource.Image, source, isEncoded ) );
		SamplerDescriptor sampler = new( ClampedEdges, isFiltered ? Linear : Nearest, 0, 0, 0, 0, 0 );
		_plan.Samplers.Add( new SamplerPatch( record + FillSource.Sampler, _textures.GetSampler( sampler ) ) );
	}

	private void LeaveTargets()
	{
		FlushGroup();
		_targetCount = 0;
		_depth = null;
	}
}
