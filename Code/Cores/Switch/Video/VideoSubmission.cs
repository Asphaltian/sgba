namespace Emulotl.Switch;

public sealed class VideoSubmission
{
	private readonly Host1x _processor;
	private byte[] _commands = [];
	private int _size;

	public GpuJob Job { get; }
	public KernelTimer Fence { get; }
	public List<uint> Reached { get; } = new();
	public long Deadline { get; set; }

	public VideoSubmission( Host1x processor, Action<VideoSubmission> finished )
	{
		_processor = processor;
		Job = new GpuJob( Process );
		Fence = new KernelTimer( () => finished( this ) );
	}

	public Span<byte> Add( int size )
	{
		if ( _commands.Length < _size + size )
			Array.Resize( ref _commands, _size + size );
		_size += size;
		return _commands.AsSpan( _size - size, size );
	}

	public void Clear()
	{
		_size = 0;
		Reached.Clear();
	}

	private void Process() => _processor.Execute( _commands.AsSpan( 0, _size ), Reached );
}
