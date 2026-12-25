namespace Emulotl.Switch;

public sealed class Nvdec
{
	private enum Codec
	{
		H264 = 3,
		Vp9 = 9,
	}

	private readonly NvdecRegisters _registers;
	private readonly H264Unit _h264;
	private readonly Vp9Unit _vp9;

	public Nvdec( GpuMemory memory )
	{
		_registers = new NvdecRegisters( memory );
		_h264 = new H264Unit( memory, _registers );
		_vp9 = new Vp9Unit( memory, _registers );
	}

	public void Write( int register, uint value )
	{
		if ( register >= NvdecRegisters.Count )
			return;

		_registers[register] = value;
		if ( register == NvdecRegisters.Execute )
			Decode( (Codec)_registers[NvdecRegisters.Codec] );
	}

	private void Decode( Codec codec )
	{
		switch ( codec )
		{
			case Codec.H264:
				_h264.Decode();
				break;
			case Codec.Vp9:
				_vp9.Decode();
				break;
			default:
				EmuLog.Write( LogCategory.Hardware, LogLevel.Stub, $"NVDEC has no codec {(int)codec}" );
				break;
		}
	}
}
