namespace Emulotl.Switch;

public readonly record struct ComputeMemory( int Local, int Shared );

public readonly struct ComputeDescriptor
{
	public const int BufferCount = 8;

	private const int WordCount = 64;
	private const int BufferWord = 29;

	private readonly uint[] _words;

	private ComputeDescriptor( uint[] words ) => _words = words;

	public uint Program => _words[8];
	public bool HasSharedIndices => (_words[11] >> 30 & 1) != 0;
	public int GroupsX => (int)_words[12];
	public int GroupsY => (int)(_words[13] & 0xFFFF);
	public int GroupsZ => (int)(_words[13] >> 16);
	public int SizeX => (int)(_words[18] >> 16);
	public int SizeY => (int)(_words[19] & 0xFFFF);
	public int SizeZ => (int)(_words[19] >> 16);
	public ComputeMemory Memory => new( (int)(_words[45] & 0xFFFFFF) + (int)(_words[46] & 0xFFFFFF), (int)(_words[17] & 0x3FFFF) );

	public static ComputeDescriptor Read( GpuMemory memory, ulong address )
	{
		uint[] words = new uint[WordCount];
		memory.ReadWords( address, words );
		return new ComputeDescriptor( words );
	}

	public BufferRange GetBuffer( int index )
	{
		if ( (_words[20] >> index & 1) == 0 )
			return default;

		uint high = _words[BufferWord + index * 2 + 1];
		return new BufferRange( _words[BufferWord + index * 2] | (ulong)(high & 0xFF) << 32, high >> 15 );
	}
}
