namespace Emulotl.Switch;

public sealed class HeapAllocator
{
	private const int Alignment = 16;

	private readonly SortedDictionary<int, int> _free = new();

	public int Free { get; private set; }

	public HeapAllocator( int start, int size )
	{
		_free[start] = size;
		Free = size;
	}

	public static int Round( int size ) => size + Alignment - 1 & -Alignment;

	public bool TryAllocate( int size, out int start )
	{
		size = Round( size );
		start = -1;
		int length = 0;
		foreach ( (int at, int available) in _free )
		{
			if ( available < size )
				continue;

			start = at;
			length = available;
			break;
		}

		if ( start < 0 )
			return false;

		_free.Remove( start );
		if ( length > size )
			_free[start + size] = length - size;
		Free -= size;
		return true;
	}

	public void Release( int start, int size )
	{
		size = Round( size );
		Free += size;
		if ( _free.Remove( start + size, out int next ) )
			size += next;

		foreach ( (int at, int length) in _free )
		{
			if ( at > start )
				break;
			if ( at + length != start )
				continue;

			_free[at] = length + size;
			return;
		}

		_free[start] = size;
	}
}
