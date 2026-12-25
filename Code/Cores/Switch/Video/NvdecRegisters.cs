namespace Emulotl.Switch;

public sealed class NvdecRegisters( GpuMemory memory )
{
	public const int Codec = 0x80;
	public const int Execute = 0xC0;
	public const int Setup = 0x101;
	public const int Stream = 0x102;
	public const int Luma = 0x10C;
	public const int Chroma = 0x11D;
	public const int Vp9Probabilities = 0x170;
	public const int Vp9Counts = 0x171;
	public const int Vp9NewVectors = 0x175;
	public const int Vp9OldVectors = 0x176;
	public const int Count = 0x200;
	public const int SurfaceCount = 17;

	private readonly uint[] _values = new uint[Count];

	public uint this[int register]
	{
		get => _values[register];
		set => _values[register] = value;
	}

	public ulong GetSource( int register ) => memory.TryTranslate( VideoMemory.GetAddress( _values[register] ), out ulong source ) ? source : 0;

	public void Read( int register, Span<byte> target ) => memory.Read( VideoMemory.GetAddress( _values[register] ), target );

	public void Write( int register, ReadOnlySpan<byte> source ) => memory.Write( VideoMemory.GetAddress( _values[register] ), source );
}
