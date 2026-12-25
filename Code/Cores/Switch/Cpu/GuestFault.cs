namespace Emulotl.Switch;

public sealed class GuestFault : Exception
{
	public ulong Address { get; }

	public GuestFault( string message, ulong address ) : base( $"{message} at 0x{address:X}" )
	{
		Address = address;
	}
}
