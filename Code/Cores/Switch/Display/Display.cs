namespace Emulotl.Switch;

public sealed class Display
{
	public const int Width = 1920;
	public const int Height = 1080;
	public const int PanelWidth = 1280;
	public const int PanelHeight = 720;

	private readonly Kernel _kernel;
	private readonly MemoryMaps _maps;
	private readonly GpuQueue _queue;
	private readonly IGpuRenderer _renderer;
	private readonly Presentation[] _presentations = new Presentation[GpuQueue.FramesAhead];
	private readonly KernelTimer _timer;
	private readonly SortedDictionary<ulong, BufferQueue> _layers = new();
	private ulong _nextLayer = 1;
	private long _frame;
	private bool _isDrawnByCpu = true;

	public KernelEvent VerticalBlank { get; }
	public FrameImage Image { get; } = new();

	public Display( Kernel kernel, MemoryMaps maps, GpuQueue queue, IGpuRenderer renderer )
	{
		_kernel = kernel;
		_maps = maps;
		_queue = queue;
		_renderer = renderer;
		for ( int i = 0; i < _presentations.Length; i++ )
			_presentations[i] = new Presentation( Present );
		VerticalBlank = new KernelEvent( kernel );
		_timer = new KernelTimer( Refresh );
		_kernel.Schedule( _timer, Kernel.CyclesPerFrame );
	}

	public ulong CreateLayer()
	{
		_layers[_nextLayer] = new BufferQueue( _kernel );
		return _nextLayer++;
	}

	public BufferQueue GetLayer( ulong id ) => _layers.GetValueOrDefault( id );

	public void CloseLayer( ulong id )
	{
		if ( _layers.Remove( id, out BufferQueue layer ) )
			layer.FreeSlot.Signal();
	}

	private void Refresh()
	{
		if ( _isDrawnByCpu )
			_queue.Wait( GetPresentation().Job );
		_frame++;
		_kernel.Schedule( _timer, Kernel.CyclesPerFrame );
		VerticalBlank.Signal();
		Presentation presentation = GetPresentation();
		_queue.Wait( presentation.Job );
		presentation.Pictures.Clear();
		foreach ( BufferQueue layer in _layers.Values )
		{
			if ( layer.Acquire( _frame ) is { } slot && _maps.GetById( slot.Buffer.MapId ) is { } map )
				presentation.Pictures.Add( (map.Address + slot.Buffer.Offset, slot.Buffer, slot.Area) );
		}

		if ( presentation.Pictures.Count > 0 )
			_queue.Enqueue( presentation.Job );
	}

	private Presentation GetPresentation() => _presentations[(int)(_frame % GpuQueue.FramesAhead)];

	private void Present( Presentation presentation )
	{
		foreach ( (ulong address, GraphicBuffer buffer, PictureArea area) in presentation.Pictures )
		{
			_isDrawnByCpu = !_renderer.TryPresent( _kernel.Memory, address, area );
			if ( _isDrawnByCpu )
				Image.Read( _kernel.Memory, address, buffer, area );
		}
	}
}
