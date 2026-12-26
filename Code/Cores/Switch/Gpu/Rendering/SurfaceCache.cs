using System.Buffers.Binary;

namespace Emulotl.Switch;

public sealed class SurfaceCache
{
	private const long PlansToLive = 600;
	private const ulong PageSize = GuestMemory.PageSize;

	private readonly Dictionary<ulong, List<RenderSurface>> _surfaces = new();
	private readonly SweepQueue<RenderSurface> _sweep = new();
	private long _draws;

	public int Count { get; private set; }

	public RenderSurface Get( FramePlan plan, GpuMemory memory, ulong address, int width, int height, SampleGrid samples, in SurfaceFormat kind, ulong size )
	{
		if ( !memory.TryTranslate( address, out ulong guest ) )
			return null;

		if ( !_surfaces.TryGetValue( address, out List<RenderSurface> surfaces ) )
			_surfaces[address] = surfaces = new List<RenderSurface>();
		foreach ( RenderSurface surface in surfaces )
		{
			if ( surface.Width == width && surface.Height == height && surface.Samples == samples && surface.Kind == kind && surface.GuestAddress == guest )
				return surface;
		}

		RenderSurface created = new()
		{
			Memory = memory,
			Address = address,
			GuestAddress = guest,
			Width = width,
			Height = height,
			Samples = samples,
			Kind = kind,
			Format = kind.Host,
			Size = size,
			IsWritable = kind.IsImage,
		};
		plan.Create( created, created.CreateHost );
		surfaces.Add( created );
		_sweep.Add( created );
		Count++;
		return created;
	}

	public RenderSurface Get( FramePlan plan, GpuMemory memory, in SurfaceBinding binding )
		=> Get( plan, memory, binding.Address, binding.Width, binding.Height, binding.Samples, binding.Kind, binding.Size );

	public void Touch( FramePlan plan, GpuMemory memory, RenderSurface surface )
	{
		surface.LastDraw = ++_draws;
		surface.LastPlan = plan.Number;
		surface.HasContent = true;
		if ( surface.Changes == memory.Changes )
			return;

		Observe( memory, surface );
		surface.Changes = memory.Changes;
	}

	private static void Observe( GpuMemory memory, RenderSurface surface )
	{
		surface.Version = WatchInside( memory, surface );
		int edges = WatchEdges( memory, surface );
		if ( edges == surface.EdgeVersion )
			return;

		surface.EdgeVersion = edges;
		surface.EdgeHash = HashEdges( memory, surface );
	}

	private static ulong GetInsideStart( RenderSurface surface ) => surface.Address + PageSize - 1 & ~(PageSize - 1);

	private static ulong GetInsideEnd( RenderSurface surface ) => Math.Max( surface.Address + surface.Size & ~(PageSize - 1), GetInsideStart( surface ) );

	private static int WatchInside( GpuMemory memory, RenderSurface surface )
	{
		ulong start = GetInsideStart( surface );
		return BufferCache.Watch( memory, start, GetInsideEnd( surface ) - start );
	}

	private static int WatchEdges( GpuMemory memory, RenderSurface surface )
	{
		ulong start = GetInsideStart( surface );
		ulong end = surface.Address + surface.Size;
		int first = BufferCache.Watch( memory, surface.Address, Math.Min( start, end ) - surface.Address );
		ulong tail = GetInsideEnd( surface );
		return tail < end ? Math.Max( first, BufferCache.Watch( memory, tail, end - tail ) ) : first;
	}

	private static ulong HashEdges( GpuMemory memory, RenderSurface surface )
	{
		ulong start = GetInsideStart( surface );
		ulong end = surface.Address + surface.Size;
		ulong hash = Hash( memory, surface.Address, Math.Min( start, end ), 0 );
		return Hash( memory, GetInsideEnd( surface ), end, hash );
	}

	private static ulong Hash( GpuMemory memory, ulong start, ulong end, ulong hash )
	{
		const ulong Multiplier = 0x9E3779B97F4A7C15;

		if ( start >= end )
			return hash;

		Span<byte> bytes = stackalloc byte[(int)(end - start + 7 & ~7ul)];
		bytes.Clear();
		memory.Read( start, bytes[..(int)(end - start)] );
		for ( int i = 0; i < bytes.Length; i += 8 )
			hash = ulong.RotateLeft( (hash ^ BinaryPrimitives.ReadUInt64LittleEndian( bytes[i..] )) * Multiplier, 31 );
		return hash;
	}

	public RenderSurface Find( GpuMemory memory, ulong address, int width, int height )
	{
		if ( !_surfaces.TryGetValue( address, out List<RenderSurface> surfaces ) )
			return null;

		RenderSurface best = null;
		foreach ( RenderSurface surface in surfaces )
		{
			if ( !surface.HasContent || surface.Width < width || surface.Height < height )
				continue;
			if ( best is null || surface.LastDraw > best.LastDraw )
				best = surface;
		}

		return best is not null && IsCurrent( memory, best ) ? best : null;
	}

	public RenderSurface FindPart( GpuMemory memory, ulong address, int width, int alignedWidth, int height )
	{
		if ( !_surfaces.TryGetValue( address, out List<RenderSurface> surfaces ) )
			return null;

		RenderSurface best = null;
		foreach ( RenderSurface surface in surfaces )
		{
			if ( surface.HasContent && surface.Width >= width && surface.Width <= alignedWidth
				&& surface.Height == height && !surface.Kind.IsDepth && (best is null || surface.LastDraw > best.LastDraw) )
				best = surface;
		}

		return best is not null && IsCurrent( memory, best ) ? best : null;
	}

	public RenderSurface FindGuest( ulong guest )
	{
		RenderSurface best = null;
		foreach ( List<RenderSurface> surfaces in _surfaces.Values )
		{
			foreach ( RenderSurface surface in surfaces )
			{
				if ( surface.GuestAddress == guest && surface.HasContent && !surface.Kind.IsDepth && (best is null || surface.LastDraw > best.LastDraw) )
					best = surface;
			}
		}

		return best is not null && IsCurrent( best.Memory, best ) ? best : null;
	}

	public static bool IsCurrent( GpuMemory memory, RenderSurface surface )
	{
		if ( surface.Changes == memory.Changes )
			return true;

		int edges = WatchEdges( memory, surface );
		if ( edges != surface.EdgeVersion )
			memory.Guest.Settle( edges );
		if ( WatchInside( memory, surface ) != surface.Version || edges != surface.EdgeVersion && HashEdges( memory, surface ) != surface.EdgeHash )
		{
			surface.HasContent = false;
			return false;
		}

		surface.EdgeVersion = edges;

		surface.Changes = memory.Changes;
		return true;
	}

	private bool IsKept( RenderSurface surface )
		=> surface.HasContent
			&& surface.Memory.TryTranslate( surface.Address, out ulong guest )
			&& guest == surface.GuestAddress
			&& !IsReplaced( surface )
			&& IsCurrent( surface.Memory, surface );

	private bool IsReplaced( RenderSurface surface )
	{
		foreach ( List<RenderSurface> surfaces in _surfaces.Values )
		{
			foreach ( RenderSurface other in surfaces )
			{
				if ( other.HasContent && other.LastDraw > surface.LastDraw
					&& other.GuestAddress < surface.GuestAddress + surface.Size && surface.GuestAddress < other.GuestAddress + other.Size )
					return true;
			}
		}

		return false;
	}

	public void Sweep( FramePlan plan )
	{
		_sweep.Begin();
		while ( _sweep.TryTake( out RenderSurface surface ) )
		{
			if ( surface.LastPlan + PlansToLive >= plan.Number || IsKept( surface ) )
			{
				_sweep.Add( surface );
				continue;
			}

			_surfaces[surface.Address].Remove( surface );
			plan.Retired.Add( surface );
			Count--;
			if ( surface.Snapshot is not null )
				plan.Retired.Add( surface.Snapshot );
			if ( surface.Stencil is not null )
				plan.Retired.Add( surface.Stencil );
			if ( surface.Words is not null )
				plan.Retired.Add( surface.Words );
		}
	}
}
