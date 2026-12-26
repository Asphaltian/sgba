namespace Emulotl.Switch;

public sealed partial class Renderer
{
	private const int SamplerPool = 0x557;
	private const int TexturePool = 0x55D;
	private const int SamplerSelection = 0x48D;
	private const int TextureBufferIndex = 0x982;
	private const int DescriptorSize = 32;
	private const int TextureIndexMask = 0xFFFFF;
	private const int SamplerIndexShift = 20;
	private const int OrderShift = 12;
	private const uint IdentityOrder = 0xB1A;
	private const uint RedChannel = 2;
	private const uint GreenChannel = 3;
	private const uint BlueChannel = 4;
	private const uint ChannelMask = 7;
	private const int ComparisonShift = 24;
	private const int SamplesShift = 29;
	private const uint LinearFlag = 1 << 27;
	private const uint FixedFlag = 1u << 31;
	private const int BorderWords = 5;
	private const int StorageLimit = FramePlan.Space - SplitWords << 2;

	private void WriteStage( uint[] registers, GpuMemory memory, TranslatedShader shader, ReadOnlySpan<BufferRange> ranges, StageLayout layout, int record, bool hasSharedIndices )
	{
		uint[] words = _plan.Words;
		for ( int i = 0; i < layout.Uniforms.Length; i++ )
		{
			if ( layout.Uniforms[i] < 0 )
				continue;

			BufferRange range = i < ranges.Length ? ranges[i] : default;
			words[record + layout.Uniforms[i]] = (uint)_buffers.Get( _plan, memory, range.Address, range.Size, shader.UniformSizes[i] * 4 );
		}

		for ( int i = 0; i < shader.Storages.Count; i++ )
		{
			(ulong address, int size) = ReadStorage( memory, shader, i, ranges );
			int at = record + layout.Storages + i * StageLayout.StorageSize;
			bool hasSpace = _plan.HasSpace( size >> 2 );
			if ( !hasSpace )
				Report( $"No space for a storage buffer of {size} bytes" );
			words[at] = !hasSpace ? 0 : (uint)(shader.WrittenStorages.Contains( i ) ? _buffers.GetWritten( _plan, memory, address, size ) : _buffers.Get( _plan, memory, address, size ));
			words[at + 1] = hasSpace ? (uint)size >> 2 : 0;
		}

		for ( int i = 0; i < shader.Textures.Count; i++ )
			WriteTexture( registers, memory, shader.Textures[i], ranges, record + layout.Textures + i * StageLayout.TextureSize, hasSharedIndices, shader.FixedLevels.Contains( i ) );
	}

	private static (ulong Address, int Size) ReadStorage( GpuMemory memory, TranslatedShader shader, int index, ReadOnlySpan<BufferRange> ranges )
	{
		ulong at = ranges[0].Address + (ulong)shader.Storages[index] * 4;
		return (memory.Read64( at ), (int)Math.Clamp( memory.Read32( at + 8 ) + 3UL & ~3UL, 4, StorageLimit ));
	}

	private static int CountStorageWords( Engine3D engine, TranslatedShader shader, int stage )
		=> shader is null ? 0 : CountStorageWords( engine.Memory, shader, GetUniforms( engine, stage ) );

	private static int CountStorageWords( GpuMemory memory, TranslatedShader shader, ReadOnlySpan<BufferRange> ranges )
	{
		long words = 0;
		for ( int i = 0; i < shader.Storages.Count; i++ )
			words += ReadStorage( memory, shader, i, ranges ).Size >> 2;
		return (int)Math.Min( words, StorageLimit >> 2 );
	}

	private void WriteTexture( uint[] registers, GpuMemory memory, in TextureBinding binding, ReadOnlySpan<BufferRange> ranges, int at, bool hasSharedIndices, bool hasFixedLevels )
	{
		uint handle = ReadHandle( memory, binding.Texture, ranges, (int)registers[TextureBufferIndex] );
		uint samplerHandle = binding.Sampler == UniformSource.None ? handle : ReadHandle( memory, binding.Sampler, ranges, (int)registers[TextureBufferIndex] );
		uint textureIndex = handle & TextureIndexMask;
		uint samplerIndex = hasSharedIndices ? textureIndex : samplerHandle >> SamplerIndexShift;

		TextureDescriptor texture = ReadTexture( registers, memory, textureIndex );
		Span<uint> words = stackalloc uint[TextureDescriptor.Words];
		memory.ReadWords( GetPool( registers, SamplerPool ) + samplerIndex * DescriptorSize, words );
		SamplerDescriptor sampler = SamplerDescriptor.Read( words );
		if ( !texture.IsNormalized && texture.Kind != 0 )
			Report( "Texture coordinates in texels are not supported" );
		if ( texture.IsInteger )
			sampler = sampler.Nearest;

		TextureDescriptor limited = texture.Limit( sampler );
		if ( !hasFixedLevels )
			texture = limited;
		else if ( limited != texture )
			Report( "Sampler level limits are ignored for a texture that is also read by texel" );

		HostImage image = _textures.Get( _plan, memory, texture, binding.Shape, _targetCount > 0 ? _targets[0] : null );
		uint order = texture.HasDepthInGreen ? Exchange( texture.Order, RedChannel, GreenChannel ) : texture.Order;
		bool isStencil = image is RenderSurface { Kind.HasStencil: true } && (order & ChannelMask) == GreenChannel;
		if ( isStencil )
		{
			order = Exchange( order, RedChannel, GreenChannel );
			sampler = sampler.Nearest;
		}

		uint state = (uint)sampler.Comparison << ComparisonShift | (sampler.IsLinear ? LinearFlag : 0) | (texture.IsFloat ? 0 : FixedFlag);
		bool isEncoded = texture.IsEncoded;
		if ( _textures.Copies.Count > 0 )
			AddSteps( _textures.Copies );
		if ( image is RenderSurface surface )
			image = isStencil ? GetStencil( surface ) : Sample( surface );
		Color border = sampler.Border;
		if ( image.Kind.IsReversed )
		{
			order = Exchange( order, RedChannel, BlueChannel );
			border = new Color( border.b, border.g, border.r, border.a );
		}

		if ( image.Kind.IsLinearized && !isEncoded )
		{
			state |= FillSource.EncodeFlag;
			border = new Color( Decode( border.r ), Decode( border.g ), Decode( border.b ), border.a );
		}

		isEncoded &= !image.Kind.IsLinearized;

		_plan.Words[at + 1] = state | order << OrderShift | (uint)texture.Samples.CountBits << SamplesShift;
		_plan.Words[at + 2] = WriteBorder( sampler.GetAxes( CountAxes( binding.Shape ) ), border );
		_plan.Images.Add( new ImagePatch( at, image, isEncoded ) );
		_plan.Samplers.Add( new SamplerPatch( at + 1, _textures.GetSampler( sampler ) ) );
	}

	private static TextureDescriptor ReadTexture( uint[] registers, GpuMemory memory, uint index )
	{
		Span<uint> words = stackalloc uint[TextureDescriptor.Words];
		memory.ReadWords( GetPool( registers, TexturePool ) + index * DescriptorSize, words );
		return TextureDescriptor.Read( words );
	}

	private RenderSurface GetImage( Engine3D engine, in TextureBinding binding )
	{
		uint[] registers = engine.Registers;
		uint handle = ReadHandle( engine.Memory, binding.Texture, GetUniforms( engine, PixelStageIndex ), (int)registers[TextureBufferIndex] );
		TextureDescriptor texture = ReadTexture( registers, engine.Memory, handle & TextureIndexMask );
		if ( !texture.IsWord || !texture.IsBlockLinear || texture.BaseLevel != 0 )
		{
			Report( $"Images of format 0x{texture.Format:X} are not supported" );
			return null;
		}

		SurfaceFormat kind = SurfaceFormat.Image;
		BlockLayout blocks = new( texture.Width * kind.TexelSize, texture.Height, texture.BlockHeightBits, texture.BlockDepthBits );
		RenderSurface surface = _surfaces.Get( _plan, engine.Memory, texture.Address, texture.Width, texture.Height, SampleGrid.Single, kind, (ulong)blocks.SliceExtent );
		if ( surface is not { Words: null } )
			return surface;

		surface.Words = new RenderSurface { Width = surface.Width, Height = surface.Height, Format = ImageFormat.R32_UINT, Kind = kind, IsWritable = true };
		_plan.Create( surface.Words, surface.Words.CreateHost );
		return surface;
	}

	private static float Decode( float value ) => value <= 0.04045f ? value / 12.92f : MathF.Pow( (value + 0.055f) / 1.055f, 2.4f );

	private static int CountAxes( TextureShape shape ) => shape switch
	{
		TextureShape.Line or TextureShape.LineArray => 1,
		TextureShape.Plane or TextureShape.PlaneArray => 2,
		TextureShape.Volume or TextureShape.VolumeArray => 3,
		_ => 0,
	};

	private uint WriteBorder( uint axes, Color color )
	{
		if ( axes == 0 || !_plan.HasSpace( BorderWords ) )
			return 0;

		int at = _plan.Reserve( BorderWords );
		Span<uint> words = _plan.Words.AsSpan( at, BorderWords );
		words[0] = axes;
		words[1] = ToBits( color.r );
		words[2] = ToBits( color.g );
		words[3] = ToBits( color.b );
		words[4] = ToBits( color.a );
		return (uint)(_plan.Start + at);
	}

	private void AddSteps( List<PlanStep> steps )
	{
		FlushGroup();
		_plan.AddSteps( steps );
		steps.Clear();
	}

	private RenderSurface GetSnapshot( RenderSurface surface )
	{
		bool isExpanded = surface.Samples.Count > 1;
		if ( surface.Snapshot is null )
		{
			surface.Snapshot = new RenderSurface
			{
				Width = surface.Width,
				Height = surface.Height,
				Format = isExpanded && surface.Kind.IsDepth ? ImageFormat.R32F : surface.Format,
				Kind = isExpanded && surface.Kind.IsDepth ? new SurfaceFormat( ImageFormat.R32F, surface.Kind.TexelSize ) : surface.Kind,
				IsWritable = true,
			};
			_plan.Create( surface.Snapshot, surface.Snapshot.CreateHost );
		}

		if ( surface.SnapshotDraw == surface.LastDraw )
			return surface.Snapshot;

		FlushGroup();
		surface.SnapshotDraw = surface.LastDraw;
		ref PlanStep step = ref _plan.AddStep( surface.Kind.IsDepth && !isExpanded ? PlanStepKind.Copy : PlanStepKind.CopySlice );
		step.Source = surface;
		step.Target = surface.Snapshot;
		return surface.Snapshot;
	}

	private RenderSurface GetStencil( RenderSurface surface )
	{
		if ( surface.Samples.Count > 1 )
		{
			Report( "Reading the stencil of a multisampled surface is not supported" );
			return Sample( surface );
		}

		if ( surface.Stencil is null )
		{
			SurfaceFormat kind = new( ImageFormat.R32F, 4 );
			surface.Stencil = new RenderSurface { Width = surface.Width, Height = surface.Height, Format = kind.Host, Kind = kind };
			_plan.Create( surface.Stencil, surface.Stencil.CreateHost );
		}

		if ( surface.StencilDraw == surface.LastDraw )
			return surface.Stencil;

		FlushGroup();
		surface.StencilDraw = surface.LastDraw;
		RenderSurface sum = GetPlaceholder( surface.Width, surface.Height, SampleGrid.Single );
		_plan.AddStep( PlanStepKind.ClearColor ).Color = sum;
		for ( int bit = 0; bit < FillSource.StencilBits; bit++ )
		{
			int record = WriteFill( [ToBits( (1 << bit) / 255f ), 0, 0, 0], 0, new CopyArea( -1f, 1f, 1f, -1f ) );
			AddRectangle( PlanStepKind.Draw, _pipelines.StencilTests[bit], record, sum, surface );
		}

		sum.IsWritten = true;
		int picture = _plan.Reserve( FillSource.PictureWords );
		WritePicture( picture, Sample( sum ), CreateArea( 0, 0, sum.Width, sum.Height ), IdentityOrder << OrderShift, false, false );
		AddRectangle( PlanStepKind.Draw, _pipelines.Words, picture, surface.Stencil, null );
		surface.Stencil.IsWritten = true;
		surface.IsWritten = true;
		if ( surface != _depth )
			Sample( surface );
		return Sample( surface.Stencil );
	}

	private RenderSurface Sample( RenderSurface surface )
	{
		if ( surface.Samples.Count > 1 || surface == _depth || Array.IndexOf( _targets, surface, 0, _targetCount ) >= 0 )
			return GetSnapshot( surface );

		if ( !surface.IsWritten )
			return surface;

		FlushGroup();
		_plan.AddStep( PlanStepKind.Sample ).Color = surface;
		surface.IsWritten = false;
		return surface;
	}

	private static ulong GetPool( uint[] registers, int method ) => (ulong)registers[method] << 32 | registers[method + 1];

	private static uint ReadHandle( GpuMemory memory, UniformSource source, ReadOnlySpan<BufferRange> ranges, int textureBuffer )
	{
		int slot = source.Slot < 0 ? textureBuffer : source.Slot;
		return slot < ranges.Length ? memory.Read32( ranges[slot].Address + (ulong)source.Offset * 4 ) : 0;
	}

	private static uint Exchange( uint order, uint first, uint second )
	{
		uint result = 0;
		for ( int shift = 0; shift < OrderShift; shift += 3 )
		{
			uint channel = order >> shift & 7;
			result |= (channel == first ? second : channel == second ? first : channel) << shift;
		}

		return result;
	}

	public void Clear( Engine3D engine, uint value )
	{
		const uint DepthBit = 1;
		const uint StencilBit = 2;
		const uint ScissorFlag = 0x100;

		uint[] registers = engine.Registers;
		GpuMemory memory = engine.Memory;
		Prepare();
		uint channels = value >> 2 & AllChannels;
		int layer = (int)(value >> 10 & 0x3FF);
		RenderSurface color = null;
		if ( channels != 0 && StateReader.TryGetColor( engine, (int)(value >> 6 & 7), layer, out SurfaceBinding binding ) )
			color = _surfaces.Get( _plan, memory, binding );

		RenderSurface depth = null;
		if ( (value & (DepthBit | StencilBit)) != 0 && StateReader.TryGetDepth( engine, layer, out SurfaceBinding depthBinding ) )
			depth = _surfaces.Get( _plan, memory, depthBinding );
		if ( color is null && depth is null )
			return;

		LeaveTargets();
		RenderSurface main = color ?? depth;
		PixelRectangle full = new( 0, 0, main.PixelWidth, main.PixelHeight );
		PixelRectangle area = full.Intersect( StateReader.GetScreen( engine ) );
		if ( (registers[ClearFlags] & ScissorFlag) != 0 )
			area = StateReader.GetScissor( engine, area );
		if ( area.IsEmpty )
			return;

		Span<uint> tint = registers.AsSpan( ClearColorValue, 4 );
		if ( color is not null )
		{
			color.IsWritten = true;
			_surfaces.Touch( _plan, memory, color );
		}

		if ( color is not null && channels == AllChannels && area == full )
		{
			Vector4 clear = new( StateReader.ToFloat( tint[0] ), StateReader.ToFloat( tint[1] ), StateReader.ToFloat( tint[2] ), StateReader.ToFloat( tint[3] ) );
			ref PlanStep step = ref _plan.AddStep( PlanStepKind.ClearColor );
			step.Color = color;
			step.Value = clear;
			color = null;
		}

		if ( color is null && depth is null )
			return;

		if ( depth is not null )
		{
			depth.IsWritten = true;
			_surfaces.Touch( _plan, memory, depth );
		}

		uint stencilMask = depth is null || !depth.Kind.HasStencil || (value & StencilBit) == 0 ? 0 : (registers[ClearFlags] & 1) != 0 ? registers[StencilWriteMask] & 0xFF : 0xFF;
		FillState fill = new( color is null ? 0 : channels, depth is not null && (value & DepthBit) != 0, stencilMask, registers[ClearStencilValue] & 0xFF );
		int record = WriteFill( tint, registers[ClearDepthValue], ToClipSpace( new CopyArea( area.Left, area.Top, area.Right, area.Bottom ), main.PixelWidth, main.PixelHeight ) );
		AddRectangle( PlanStepKind.Draw, _pipelines.Get( fill ), record, color ?? GetPlaceholder( depth.Width, depth.Height, depth.Samples ), depth );
	}

	private int WriteFill( ReadOnlySpan<uint> color, uint depth, in CopyArea place )
	{
		int record = _plan.Reserve( FillSource.FillWords );
		Span<uint> words = _plan.Words.AsSpan( record, FillSource.FillWords );
		color.CopyTo( words );
		words[FillSource.Depth] = depth;
		words[FillSource.Left] = ToBits( place.Left );
		words[FillSource.Top] = ToBits( place.Top );
		words[FillSource.Right] = ToBits( place.Right );
		words[FillSource.Bottom] = ToBits( place.Bottom );
		return record;
	}

	private void AddRectangle( PlanStepKind kind, Pipeline pipeline, int record, RenderSurface color, RenderSurface depth )
	{
		const int Corners = 6;

		IndexRange indices = _buffers.GetSequence( _plan, Primitive.Triangles, Corners );
		int argument = _plan.AddArguments( Corners, 1, (uint)indices.First, (uint)(_plan.Start + record) );
		AddDraw( kind, new PassPipeline( pipeline ), color, depth, argument, 1 );
	}

	public bool TryPresent( GuestMemory memory, ulong address, in PictureArea area )
	{
		if ( _surfaces.FindGuest( address ) is not { } surface )
			return false;

		Prepare();
		LeaveTargets();
		surface = Sample( surface );

		float left = area.IsCropped ? area.Left : 0f;
		float right = area.IsCropped ? area.Right : surface.Width;
		float top = area.IsCropped ? area.Top : 0f;
		float bottom = area.IsCropped ? area.Bottom : surface.Height;
		if ( area.IsMirrored )
			(left, right) = (right, left);
		if ( area.IsUpsideDown )
			(top, bottom) = (bottom, top);

		int record = _plan.Reserve( FillSource.PictureWords );
		WritePicture( record, surface, new CopyArea( left, top, right, bottom ), IdentityOrder << OrderShift | (surface.Kind.IsLinearized ? FillSource.EncodeFlag : 0), false, true );
		AddRectangle( PlanStepKind.Present, _pipelines.Picture, record, null, null );
		return true;
	}
}
