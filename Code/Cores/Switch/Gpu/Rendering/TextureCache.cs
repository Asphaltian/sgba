using System.Buffers;

namespace Emulotl.Switch;

public sealed class TextureCache( SurfaceCache surfaces )
{
	private readonly record struct Key( TextureDescriptor Descriptor, TextureShape Shape );

	private struct Part
	{
		public RenderSurface Surface;
		public int Layer;
		public int Level;
		public long Draw;
	}

	private sealed class Entry
	{
		public TextureImage Image;
		public TextureLayout Layout;
		public TextureFormat Format;
		public int Layers;
		public int Mapping = -1;
		public int Changes = -1;
		public int Version = -1;
		public long Plan;
		public Part[] Parts = [];
		public TextureImage Assembled;
		public TextureImage[] Stages = [];
		public int SurfaceCount = -1;
	}

	public const int CubeFaces = 6;

	private const long PlansToLive = 600;
	private const int MaximumLayers = 2048;

	private readonly Dictionary<Key, Entry> _entries = new();
	private readonly Dictionary<SamplerDescriptor, SamplerImage> _samplers = new();
	private readonly TextureImage[] _blanks = new TextureImage[(int)TextureShape.CubeArray + 1];
	private readonly HashSet<uint> _reported = new();
	private readonly SweepQueue<Key> _sweep = new();
	private readonly List<Part> _parts = new();
	private readonly HashSet<int> _staged = new();

	public List<PlanStep> Copies { get; } = new();

	public SamplerImage GetSampler( in SamplerDescriptor descriptor )
	{
		if ( !_samplers.TryGetValue( descriptor, out SamplerImage sampler ) )
			_samplers[descriptor] = sampler = new SamplerImage( descriptor );
		return sampler;
	}

	public HostImage Get( FramePlan plan, GpuMemory memory, in TextureDescriptor descriptor, TextureShape shape, RenderSurface target = null )
	{
		Key key = new( descriptor, shape );
		if ( !_entries.TryGetValue( key, out Entry entry ) )
		{
			_entries[key] = entry = Create( descriptor, shape );
			_sweep.Add( key );
		}

		entry.Plan = plan.Number;
		if ( entry.Layout is { HasSurfaces: true } && Assemble( plan, memory, shape, entry, target ) is { } assembled )
			return assembled;

		ulong start = entry.Layout?.GetAddress( 0, 0 ) ?? descriptor.Address;
		int width = entry.Layout?.Width ?? descriptor.Width;
		int height = entry.Layout?.Height ?? descriptor.Height;
		if ( shape is TextureShape.Line or TextureShape.Plane && surfaces.Find( memory, start, width, height ) is { } surface )
		{
			surface.LastPlan = plan.Number;
			return surface;
		}

		if ( entry.Layout is null )
			return GetBlank( plan, shape );

		if ( entry.Mapping == memory.Version && entry.Changes == memory.Changes )
			return entry.Image;

		int version = BufferCache.Watch( memory, descriptor.Address, (ulong)entry.Layout.Size );
		if ( version != entry.Version || entry.Mapping != memory.Version && entry.Image is null )
		{
			memory.Guest.Settle( version );
			Load( plan, memory, descriptor, shape, entry );
		}

		entry.Version = version;
		entry.Mapping = memory.Version;
		entry.Changes = memory.Changes;
		return entry.Image;
	}

	private TextureImage Assemble( FramePlan plan, GpuMemory memory, TextureShape shape, Entry entry, RenderSurface target )
	{
		if ( entry.SurfaceCount != surfaces.Count )
			FindParts( plan, memory, shape, entry );

		int drawnLevel = shape == TextureShape.Volume && target is not null ? entry.Layout.FindLevel( target.Address ) : -1;
		for ( int i = 0; i < entry.Parts.Length; i++ )
		{
			ref Part part = ref entry.Parts[i];
			part.Surface.LastPlan = plan.Number;
			bool isDirect = IsDirect( shape, part.Level );
			if ( !isDirect && part.Level == drawnLevel || part.Draw == part.Surface.LastDraw || !SurfaceCache.IsCurrent( memory, part.Surface ) )
				continue;

			part.Draw = part.Surface.LastDraw;
			if ( isDirect )
			{
				Copies.Add( new PlanStep { Kind = PlanStepKind.CopySlice, Source = part.Surface, Target = entry.Assembled, Level = part.Level, Layer = part.Layer } );
				if ( shape == TextureShape.PlaneArray && part.Layer == entry.Layers - 1 && entry.Assembled.Depth > entry.Layers )
					Copies.Add( new PlanStep { Kind = PlanStepKind.CopySlice, Source = part.Surface, Target = entry.Assembled, Level = part.Level, Layer = entry.Layers } );
				continue;
			}

			_staged.Add( part.Level );
			Copies.Add( new PlanStep { Kind = PlanStepKind.CopySlice, Source = part.Surface, Target = entry.Stages[part.Level], Layer = part.Layer } );
		}

		foreach ( int level in _staged )
			Copies.Add( new PlanStep { Kind = PlanStepKind.Copy, Source = entry.Stages[level], Target = entry.Assembled, Level = level } );
		_staged.Clear();

		return entry.Assembled;
	}

	private void FindParts( FramePlan plan, GpuMemory memory, TextureShape shape, Entry entry )
	{
		TextureLayout layout = entry.Layout;
		entry.SurfaceCount = surfaces.Count;
		_parts.Clear();
		RenderSurface newest = null;
		bool isVolume = shape == TextureShape.Volume;
		for ( int level = 0; level < layout.LevelCount; level++ )
		{
			int width = Math.Max( layout.Width >> level, 1 );
			int height = Math.Max( layout.Height >> level, 1 );
			int count = isVolume ? layout.GetDepth( level ) : entry.Layers;
			for ( int layer = 0; layer < count; layer++ )
			{
				ulong address = isVolume ? layout.GetAddress( 0, level, layer ) : layout.GetAddress( layer, level );
				if ( surfaces.FindPart( memory, address, width, layout.AlignWidth( width ), height ) is not { } surface )
					continue;

				_parts.Add( new Part { Surface = surface, Layer = layer, Level = level } );
				if ( newest is null || surface.LastDraw > newest.LastDraw )
					newest = surface;
			}
		}

		bool isSingle = shape is TextureShape.Line or TextureShape.Plane && _parts.All( part => part.Level == 0 && part.Surface.Width == layout.Width );
		if ( newest is null || isSingle )
		{
			Discard( plan, entry );
			return;
		}

		_parts.RemoveAll( part => part.Surface.Kind.Host != newest.Kind.Host );
		SurfaceFormat kind = GetWritable( shape, newest.Kind );
		if ( entry.Assembled is null || entry.Assembled.Kind != kind )
		{
			Discard( plan, entry );
			bool hasSpareLayer = shape == TextureShape.PlaneArray && entry.Layers == CubeFaces;
			int layers = hasSpareLayer ? CubeFaces + 1 : GetHostLayers( shape, entry.Layers );
			entry.Assembled = CreateTarget( plan, shape, kind, layout.Width, layout.Height, isVolume ? layout.Depth : layers, layout.LevelCount );
			entry.Stages = layout.LevelCount == 1 || !isVolume ? [] : new TextureImage[layout.LevelCount];
		}
		else
		{
			KeepDraws( entry.Parts );
		}

		foreach ( Part part in _parts )
		{
			if ( !IsDirect( shape, part.Level ) )
				entry.Stages[part.Level] ??= CreateTarget( plan, shape, kind,
					Math.Max( layout.Width >> part.Level, 1 ), Math.Max( layout.Height >> part.Level, 1 ), layout.GetDepth( part.Level ), 1 );
		}

		entry.Parts = [.. _parts];
	}

	private static SurfaceFormat GetWritable( TextureShape shape, in SurfaceFormat kind )
	{
		if ( kind.IsDepth )
			return kind with { Host = ImageFormat.R32F };
		return shape is TextureShape.Cube or TextureShape.CubeArray && kind.Host == ImageFormat.R11G11B10F ? kind with { Host = ImageFormat.RGBA16161616F } : kind;
	}

	private static TextureImage CreateTarget( FramePlan plan, TextureShape shape, in SurfaceFormat kind, int width, int height, int depth, int levels )
	{
		TextureImage image = new() { Shape = shape, Format = kind.Host, Kind = kind, Width = width, Height = height, Depth = depth, Levels = levels, IsTarget = true };
		int size = shape switch
		{
			TextureShape.Volume when levels > 1 => GetVolumeSize( image ),
			TextureShape.Cube or TextureShape.CubeArray => GetCubeSize( image ),
			_ => 0,
		};
		plan.Create( image, () => image.CreateHost( size > 0 ? RentCleared( size ) : null, size ) );
		return image;
	}

	private static byte[] RentCleared( int size )
	{
		byte[] data = ArrayPool<byte>.Shared.Rent( size );
		Array.Clear( data );
		return data;
	}

	private static int GetVolumeSize( TextureImage image )
	{
		int size = 0;
		for ( int level = 0; level < image.Levels; level++ )
			size += Math.Max( image.Width >> level, 1 ) * Math.Max( image.Height >> level, 1 ) * Math.Max( image.Depth >> level, 1 );
		return size * image.Kind.HostTexelSize;
	}

	private static int GetCubeSize( TextureImage image )
	{
		int size = 0;
		for ( int level = 0; level < image.Levels; level++ )
			size += Math.Max( image.Width >> level, 1 ) * Math.Max( image.Height >> level, 1 );
		return size * image.Depth * image.Kind.HostTexelSize;
	}

	private static int GetHostLayers( TextureShape shape, int layers ) => shape == TextureShape.CubeArray ? Math.Max( layers, 2 * CubeFaces ) : layers;

	private static bool IsDirect( TextureShape shape, int level ) => shape != TextureShape.Volume || level == 0;

	private void KeepDraws( Part[] previous )
	{
		for ( int i = 0; i < _parts.Count; i++ )
		{
			Part part = _parts[i];
			foreach ( Part old in previous )
			{
				if ( old.Surface == part.Surface && old.Layer == part.Layer && old.Level == part.Level )
					part.Draw = old.Draw;
			}

			_parts[i] = part;
		}
	}

	private static void Discard( FramePlan plan, Entry entry )
	{
		if ( entry.Assembled is not null )
			plan.Retired.Add( entry.Assembled );
		plan.Retired.AddRange( entry.Stages.Where( stage => stage is not null ) );
		entry.Assembled = null;
		entry.Stages = [];
		entry.Parts = [];
	}

	private Entry Create( in TextureDescriptor descriptor, TextureShape shape )
	{
		Entry entry = new();
		if ( descriptor.Address == 0 || descriptor.Kind == 0 )
			return entry;

		if ( !TextureFormat.TryGet( descriptor.Format, out entry.Format ) )
		{
			if ( _reported.Add( descriptor.Format ) )
				EmuLog.Write( LogCategory.Video, LogLevel.Stub, $"Texture format 0x{descriptor.Format:X} is not supported" );
			return entry;
		}

		entry.Layers = shape switch
		{
			TextureShape.LineArray or TextureShape.PlaneArray => Math.Min( descriptor.Layers, MaximumLayers ),
			TextureShape.Cube => CubeFaces,
			TextureShape.CubeArray => descriptor.Layers / CubeFaces * CubeFaces,
			_ => 1,
		};
		if ( entry.Layers > 0 && entry.Layers <= descriptor.Layers )
			entry.Layout = new TextureLayout( descriptor, entry.Format );
		return entry;
	}

	private void Load( FramePlan plan, GpuMemory memory, in TextureDescriptor descriptor, TextureShape shape, Entry entry )
	{
		int size = entry.Layout.Size;
		byte[] source = ArrayPool<byte>.Shared.Rent( size );
		memory.Read( descriptor.Address, source.AsSpan( 0, size ) );
		if ( entry.Image is not null )
			plan.Retired.Add( entry.Image );

		int layers = GetHostLayers( shape, entry.Layers );
		entry.Image = new TextureImage
		{
			Shape = shape,
			Format = entry.Format.Host,
			Width = entry.Layout.Width,
			Height = entry.Layout.Height,
			Depth = shape == TextureShape.Volume ? entry.Layout.Depth : layers,
			Levels = entry.Layout.LevelCount,
		};
		TextureImage image = entry.Image;
		TextureLayout layout = entry.Layout;
		plan.Create( image, () => Decode( image, layout, source, layers ) );
	}

	private static void Decode( TextureImage image, TextureLayout layout, byte[] source, int layers )
	{
		byte[] data = layout.Decode( source, layers );
		ArrayPool<byte>.Shared.Return( source );
		image.CreateHost( data, layout.GetDecodedSize( layers ) );
	}

	public TextureImage GetBlank( FramePlan plan, TextureShape shape )
	{
		if ( _blanks[(int)shape] is { } blank )
			return blank;

		int depth = GetHostLayers( shape, shape == TextureShape.Cube ? CubeFaces : 1 );
		TextureImage created = new TextureImage { Shape = shape, Format = ImageFormat.RGBA8888, Width = 1, Height = 1, Depth = depth, Levels = 1 };
		plan.Create( created, () => created.CreateHost( RentCleared( depth * 4 ), depth * 4 ) );
		return _blanks[(int)shape] = created;
	}

	public void Sweep( FramePlan plan )
	{
		_sweep.Begin();
		while ( _sweep.TryTake( out Key key ) )
		{
			Entry entry = _entries[key];
			if ( entry.Plan + PlansToLive >= plan.Number )
			{
				_sweep.Add( key );
				continue;
			}

			_entries.Remove( key );
			Discard( plan, entry );
			if ( entry.Image is not null )
				plan.Retired.Add( entry.Image );
		}
	}
}
