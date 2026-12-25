namespace Emulotl.Switch;

public sealed class GpuSubmission
{
	private readonly GpuChannel _channel;
	private readonly List<ulong> _entries = new();

	public GpuJob Job { get; }
	public KernelTimer Fence { get; }
	public List<uint> Reached { get; } = new();
	public long Time { get; set; }
	public long Deadline { get; set; }
	public long Words { get; private set; }
	public uint FenceSteps { get; set; }

	public GpuSubmission( GpuChannel channel, Action<GpuSubmission> finished )
	{
		_channel = channel;
		Job = new GpuJob( Process );
		Fence = new KernelTimer( () => finished( this ) );
	}

	public void Add( ulong entry )
	{
		_entries.Add( entry );
		Words += GpuChannel.GetLength( entry );
	}

	public void Clear()
	{
		_entries.Clear();
		Words = 0;
		Reached.Clear();
	}

	private void Process()
	{
		_channel.Memory.Observe();
		_channel.Time = Time;
		_channel.Reached = Reached;
		foreach ( ulong entry in _entries )
			_channel.Submit( entry );
		_channel.Finish();
	}
}
