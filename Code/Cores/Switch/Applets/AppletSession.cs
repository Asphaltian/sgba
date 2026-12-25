namespace Emulotl.Switch;

public sealed class AppletSession( Kernel kernel )
{
	public List<byte[]> Arguments { get; } = new();
	public AppletChannel Output { get; } = new( kernel );
	public AppletChannel InteractiveOutput { get; } = new( kernel );
	public KernelEvent StateChanged { get; } = new( kernel );

	public byte[] GetArgument( int index ) => index < Arguments.Count ? Arguments[index] : [];
}
