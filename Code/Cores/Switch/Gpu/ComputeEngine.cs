namespace Emulotl.Switch;

public sealed class ComputeEngine( GpuChannel channel ) : GpuEngine
{
	public const int SamplerPool = 0x557;
	public const int TexturePool = 0x55D;
	public const int TextureBufferIndex = 0x982;

	private const int LaunchAddress = 0xAD;
	private const int LaunchMethod = 0xAF;
	private const int ReportAddress = 0x6C0;
	private const int ReportPayload = 0x6C2;
	private const int ReportControl = 0x6C3;

	private readonly InlineTransfer _transfer = new( channel );

	public GpuMemory Memory => channel.Memory;

	public override void Write( int method, uint value )
	{
		Registers[method] = value;
		switch ( method )
		{
			case InlineTransfer.LaunchMethod:
				_transfer.Launch( Registers, value );
				break;
			case InlineTransfer.DataMethod:
				_transfer.Write( value );
				break;
			case LaunchMethod:
				channel.Renderer.Dispatch( this, (ulong)Registers[LaunchAddress] << 8 );
				break;
			case ReportControl:
				if ( (value & 3) == 0 )
					channel.Memory.Write32( Address( ReportAddress ), Registers[ReportPayload] );
				else if ( (value & 3) == 2 )
					channel.WriteReport( Address( ReportAddress ), Registers[ReportPayload] );
				break;
		}
	}

	public override void WriteMany( int method, ReadOnlySpan<uint> values )
	{
		if ( method == InlineTransfer.DataMethod )
			_transfer.WriteMany( values );
		else
			base.WriteMany( method, values );
	}
}
