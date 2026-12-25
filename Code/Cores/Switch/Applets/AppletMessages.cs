namespace Emulotl.Switch;

public sealed class AppletMessages
{
	private const uint IntoForeground = 1;
	private const uint FocusChanged = 15;
	private const byte InFocus = 1;
	private const byte OutOfFocus = 2;

	private readonly Queue<uint> _messages = new();

	public KernelEvent Arrived { get; }
	public byte Focus { get; private set; } = InFocus;

	public AppletMessages( Kernel kernel )
	{
		Arrived = new KernelEvent( kernel );
		Send( IntoForeground );
		Send( FocusChanged );
	}

	public void SetFocus( bool isFocused )
	{
		byte focus = isFocused ? InFocus : OutOfFocus;
		if ( Focus == focus )
			return;

		Focus = focus;
		Send( FocusChanged );
		if ( isFocused )
			Send( IntoForeground );
	}

	public bool TryReceive( out uint message )
	{
		if ( !_messages.TryDequeue( out message ) )
			return false;

		if ( _messages.Count == 0 )
			Arrived.Clear();
		return true;
	}

	private void Send( uint message )
	{
		_messages.Enqueue( message );
		Arrived.Signal();
	}
}
