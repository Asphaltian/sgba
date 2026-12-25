namespace Emulotl.Switch;

public sealed class SpaceChange
{
	private readonly GpuMemory _space;
	private ulong _address;
	private ulong _source;
	private ulong _size;
	private byte _kind;
	private bool _isMapped;

	public GpuJob Job { get; }

	public SpaceChange( GpuMemory space )
	{
		_space = space;
		Job = new GpuJob( Apply );
	}

	public void Set( ulong address, ulong source, ulong size, byte kind, bool isMapped )
	{
		_address = address;
		_source = source;
		_size = size;
		_kind = kind;
		_isMapped = isMapped;
	}

	private void Apply()
	{
		if ( _isMapped )
			_space.Map( _address, _source, _size, _kind );
		else
			_space.Unmap( _address, _size );
	}
}
