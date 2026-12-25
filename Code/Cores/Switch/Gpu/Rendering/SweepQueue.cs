namespace Emulotl.Switch;

public sealed class SweepQueue<T>
{
	private const int PlansPerRound = 64;

	private readonly Queue<T> _items = new();
	private int _remaining;

	public void Add( T item ) => _items.Enqueue( item );

	public void Begin() => _remaining = (_items.Count + PlansPerRound - 1) / PlansPerRound;

	public bool TryTake( out T item )
	{
		item = default;
		return _remaining-- > 0 && _items.TryDequeue( out item );
	}
}
