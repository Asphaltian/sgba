namespace Emulotl.Switch;

public abstract class GpuEngine
{
	public const int MethodCount = 0xE00;

	public readonly uint[] Registers = new uint[MethodCount];

	public virtual uint Read( int method ) => Registers[method];

	public abstract void Write( int method, uint value );

	public virtual void WriteMany( int method, ReadOnlySpan<uint> values )
	{
		foreach ( uint value in values )
			Write( method, value );
	}

	protected ulong Address( int method ) => (ulong)(Registers[method] & 0xFF) << 32 | Registers[method + 1];
}
