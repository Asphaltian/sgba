namespace Emulotl.Switch;

public interface IGpuRenderer
{
	void Draw( Engine3D engine, in DrawParameters draw );

	void DrawTexture( Engine3D engine );

	void Clear( Engine3D engine, uint value );

	void Dispatch( ComputeEngine engine, ulong parameters );

	bool TryBlit( GpuChannel channel, in Blit blit );

	bool TryCopy( GpuMemory memory, ulong from, in Surface source, ulong to, in Surface target, int rowSize, int rows, bool isIdentity );

	bool TryPresent( GuestMemory memory, ulong address, in PictureArea area );

	bool IsWritten( ulong address, int size );

	ulong GetCounter( uint type, ulong address );

	void ResetCounter( uint type );
}

public record struct DrawParameters
{
	public uint Primitive;
	public bool IsIndexed;
	public int First;
	public int Count;
	public int BaseVertex;
	public int FirstInstance;
	public int InstanceCount;
	public ulong CountAddress;
	public uint[] InlineIndices;
}
