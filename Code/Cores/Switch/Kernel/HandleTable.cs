namespace Emulotl.Switch;

public sealed class HandleTable
{
	private const int Capacity = 1024;
	private const int IndexBits = 15;

	private readonly KernelObject[] _objects = new KernelObject[Capacity];
	private readonly ushort[] _generations = new ushort[Capacity];
	private int _next;
	private ushort _generation = 1;

	public uint Add( KernelObject value )
	{
		for ( int i = 0; i < Capacity; i++ )
		{
			int index = (_next + i) % Capacity;
			if ( _objects[index] != null )
				continue;

			_objects[index] = value;
			_generations[index] = _generation;
			_generation = _generation == 0x7FFF ? (ushort)1 : (ushort)(_generation + 1);
			_next = (index + 1) % Capacity;
			value.AddHandle();
			return (uint)_generations[index] << IndexBits | (uint)index;
		}

		return 0;
	}

	public T Get<T>( uint handle ) where T : KernelObject => IsValid( handle ) ? _objects[handle & (1 << IndexBits) - 1] as T : null;

	public bool Close( uint handle )
	{
		if ( !IsValid( handle ) )
			return false;

		int index = (int)(handle & (1 << IndexBits) - 1);
		KernelObject value = _objects[index];
		_objects[index] = null;
		value.RemoveHandle();
		return true;
	}

	private bool IsValid( uint handle )
	{
		uint index = handle & (1 << IndexBits) - 1;
		return index < Capacity && _objects[index] != null && _generations[index] == handle >> IndexBits;
	}
}
