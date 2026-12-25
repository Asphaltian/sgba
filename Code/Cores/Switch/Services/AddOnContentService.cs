namespace Emulotl.Switch;

public sealed class AddOnContentService( SwitchConsole console ) : Service
{
	private const ulong BaseOffset = 0x1000;

	private readonly KernelEvent _listChanged = new( console.Kernel );

	public override uint Handle( IpcCall call ) => call.Command switch
	{
		2 or 3 => Reply( call, 0u ),
		5 => Reply( call, console.Program.ProgramId + BaseOffset ),
		7 or 11 or 12 or 50 => 0,
		8 or 10 => Give( call, _listChanged ),
		100 or 101 => Open( call, new PurchaseEvents( console.Kernel ) ),
		_ => Unsupported( call ),
	};
}

public sealed class PurchaseEvents( Kernel kernel ) : Service
{
	private const uint NoPurchase = 0x320A4;

	private readonly KernelEvent _purchased = new( kernel );

	public override uint Handle( IpcCall call ) => call.Command switch
	{
		0 => 0,
		2 => Give( call, _purchased ),
		3 => NoPurchase,
		_ => Unsupported( call ),
	};
}
