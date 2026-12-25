namespace Emulotl.Switch;

public readonly struct BlockLayout
{
	public const int GobSize = GobWidth * GobHeight;
	public const int RunLength = 16;

	private const int GobWidth = 64;
	private const int GobHeight = 8;

	private readonly int _pitch;
	private readonly int _blockHeightBits;
	private readonly int _blockDepthBits;
	private readonly int _rowSize;
	private readonly int _sliceSize;

	public bool IsLinear { get; }
	public int Width { get; }
	public int Height { get; }
	public int SliceExtent => _sliceSize - (((1 << _blockDepthBits) - 1) << _blockHeightBits) * GobSize;

	public BlockLayout( int pitch, int height )
	{
		IsLinear = true;
		Width = pitch;
		Height = height;
		_pitch = pitch;
		_sliceSize = pitch * height;
	}

	public BlockLayout( int widthBytes, int height, int blockHeightBits, int blockDepthBits )
	{
		Width = widthBytes;
		Height = height;
		_blockHeightBits = blockHeightBits;
		_blockDepthBits = blockDepthBits;
		int gobsWide = (widthBytes + GobWidth - 1) / GobWidth;
		int blocksHigh = (height + (GobHeight << blockHeightBits) - 1) / (GobHeight << blockHeightBits);
		_rowSize = gobsWide * GobSize << blockHeightBits + blockDepthBits;
		_sliceSize = _rowSize * blocksHigh;
	}

	public int GetSize( int depth ) => _sliceSize * (IsLinear ? depth : (depth + (1 << _blockDepthBits) - 1) >> _blockDepthBits);

	public int GetOffset( int x, int y, int z = 0 )
	{
		if ( IsLinear )
			return z * _sliceSize + y * _pitch + x;

		int gobY = y >> 3;
		int block = (gobY >> _blockHeightBits) * _rowSize + (z >> _blockDepthBits) * _sliceSize + (x >> 6 << 9 + _blockHeightBits + _blockDepthBits);
		int gob = ((z & (1 << _blockDepthBits) - 1) << _blockHeightBits) + (gobY & (1 << _blockHeightBits) - 1);
		return block + gob * GobSize + GetGobOffset( x, y );
	}

	public static int GetGobOffset( int x, int y ) => (x & 32) << 3 | (y & 6) << 5 | (x & 16) << 1 | (y & 1) << 4 | x & 15;
}
