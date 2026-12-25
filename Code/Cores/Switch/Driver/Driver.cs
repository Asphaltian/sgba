namespace Emulotl.Switch;

public sealed class Driver( Kernel kernel, GpuQueue queue, IGpuRenderer renderer )
{
	private readonly List<DriverDevice> _devices = new();

	public GpuQueue Queue => queue;
	public GpuQueue VideoQueue { get; } = new( kernel.Memory );
	public MemoryMaps Maps { get; } = new();
	public SyncPoints Points { get; } = new();

	public uint Open( string path )
	{
		if ( Create( path ) is not { } device )
			return 0;

		_devices.Add( device );
		return (uint)_devices.Count;
	}

	public DriverDevice Find( uint descriptor ) => descriptor > 0 && descriptor <= _devices.Count ? _devices[(int)descriptor - 1] : null;

	public void Close( uint descriptor )
	{
		Find( descriptor )?.Close();
		_devices[(int)descriptor - 1] = null;
	}

	private DriverDevice Create( string path ) => path switch
	{
		"/dev/nvmap" => new MapDevice( Maps ),
		"/dev/nvhost-ctrl" => new SyncDevice( kernel, Points ),
		"/dev/nvhost-ctrl-gpu" => new GpuControlDevice( kernel ),
		"/dev/nvhost-as-gpu" => new GpuSpaceDevice( this, kernel.Memory ),
		"/dev/nvhost-gpu" => new GpuChannelDevice( kernel, Points, queue, renderer ),
		"/dev/nvhost-nvdec" or "/dev/nvhost-vic" => new VideoChannelDevice( kernel, this, path ),
		_ => null,
	};
}
