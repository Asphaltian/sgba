namespace Emulotl.Switch;

public sealed class AppletChannel( Kernel kernel )
{
	private readonly Queue<byte[]> _items = new();

	public KernelEvent Ready { get; } = new( kernel );

	public void Push( byte[] item )
	{
		_items.Enqueue( item );
		Ready.Signal();
	}

	public bool TryPop( out byte[] item )
	{
		if ( !_items.TryDequeue( out item ) )
			return false;

		if ( _items.Count == 0 )
			Ready.Clear();
		return true;
	}
}
