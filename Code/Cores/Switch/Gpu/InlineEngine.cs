namespace Emulotl.Switch;

public sealed class InlineEngine( GpuChannel channel ) : GpuEngine
{
	private readonly InlineTransfer _transfer = new( channel );

	public override void Write( int method, uint value )
	{
		Registers[method] = value;
		if ( method == InlineTransfer.LaunchMethod )
			_transfer.Launch( Registers, value );
		else if ( method == InlineTransfer.DataMethod )
			_transfer.Write( value );
	}

	public override void WriteMany( int method, ReadOnlySpan<uint> values )
	{
		if ( method == InlineTransfer.DataMethod )
			_transfer.WriteMany( values );
		else
			base.WriteMany( method, values );
	}
}
