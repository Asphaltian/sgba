namespace Emulotl.Switch;

public sealed class MemoryMap
{
	public uint Handle;
	public uint Size;
	public uint Alignment;
	public byte Kind;
	public ulong Address;
	public bool IsAllocated;
	public int Users = 1;
}

public sealed class MemoryMaps
{
	private readonly Dictionary<uint, MemoryMap> _maps = new();
	private uint _nextHandle = 1;

	public MemoryMap Create( uint size )
	{
		MemoryMap map = new() { Handle = _nextHandle++, Size = size };
		_maps[map.Handle] = map;
		return map;
	}

	public MemoryMap Get( uint handle ) => _maps.GetValueOrDefault( handle );

	public MemoryMap GetById( uint id ) => _maps.GetValueOrDefault( id );

	public void Remove( MemoryMap map ) => _maps.Remove( map.Handle );
}
