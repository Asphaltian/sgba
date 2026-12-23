namespace Emulotl.Nds;

public sealed class RenderPool<T> where T : struct
{
	public T[] Items { get; private set; } = [];
	public int Count { get; private set; }

	public ref T this[int index] => ref Items[index];

	public void Clear() => Count = 0;

	public int Allocate( int count )
	{
		int start = Count;
		int needed = start + count;
		if ( needed > Items.Length )
		{
			T[] items = new T[Math.Max( needed, Math.Max( 16, Items.Length * 2 ) )];
			Array.Copy( Items, items, start );
			Items = items;
		}

		Count = needed;
		return start;
	}

	public int Add( in T item )
	{
		int index = Allocate( 1 );
		Items[index] = item;
		return index;
	}

	public int Add( T[] source, int offset, int count )
	{
		int start = Allocate( count );
		Array.Copy( source, offset, Items, start, count );
		return start;
	}

	public ReadOnlySpan<T> Slice( int start, int count ) => Items.AsSpan( start, count );
}
