using System.Buffers;
using System.Buffers.Binary;

namespace Emulotl.Switch;

public sealed class TextureLayout
{
	private const int GobWidth = 64;
	private const int GobHeight = 8;
	private const int GobSize = GobWidth * GobHeight;
	private const int ChunkSize = 16;

	private readonly record struct Level( int Offset, int Width, int Height, int Depth, int GobsWide, int HeightBits, int DepthBits );

	private readonly TextureDescriptor _descriptor;
	private readonly TextureFormat _format;
	private readonly Level[] _levels;
	private readonly int _layerSize;
	private readonly int _first;
	private readonly int _last;

	public int Size { get; }
	public int Width { get; }
	public int Height { get; }
	public int Depth { get; }
	public int LevelCount => _last - _first + 1;
	public bool HasSurfaces => _format.BlockWidth == 1 && _descriptor.IsBlockLinear;

	public TextureLayout( in TextureDescriptor descriptor, in TextureFormat format )
	{
		_descriptor = descriptor;
		_format = format;
		int count = descriptor.Levels;
		_first = Math.Min( descriptor.BaseLevel, count - 1 );
		_last = Math.Clamp( descriptor.LastLevel, _first, count - 1 );
		Width = Math.Max( descriptor.Width >> _first, 1 );
		Height = Math.Max( descriptor.Height >> _first, 1 );
		Depth = Math.Max( descriptor.Depth >> _first, 1 );
		_levels = new Level[count];
		if ( !descriptor.IsBlockLinear )
		{
			_levels[0] = new Level( 0, Divide( descriptor.Width, format.BlockWidth ), Divide( descriptor.Height, format.BlockHeight ), 1, 0, 0, 0 );
			Size = descriptor.Pitch * _levels[0].Height;
			return;
		}

		int heightBits = descriptor.BlockHeightBits;
		int depthBits = descriptor.BlockDepthBits;
		int tileGobs = 1 << descriptor.TileWidthBits;
		int offset = 0;
		for ( int i = 0; i < count; i++ )
		{
			int width = Divide( Math.Max( descriptor.Width >> i, 1 ), format.BlockWidth );
			int height = Divide( Math.Max( descriptor.Height >> i, 1 ), format.BlockHeight );
			int depth = Math.Max( descriptor.Depth >> i, 1 );
			while ( heightBits > 0 && height <= GobHeight << heightBits - 1 )
				heightBits--;
			if ( i > 0 && depthBits > 0 && depth <= 1 << depthBits - 1 )
				depthBits--;

			int gobsWide = Divide( width * format.BlockSize, GobWidth );
			bool isSmall = depth < 1 << descriptor.BlockDepthBits || width <= GobWidth / format.BlockSize * tileGobs || height <= GobHeight << descriptor.BlockHeightBits;
			if ( !isSmall )
				gobsWide = gobsWide + tileGobs - 1 & -tileGobs;

			_levels[i] = new Level( offset, width, height, depth, gobsWide, heightBits, depthBits );
			int rows = Divide( height, GobHeight << heightBits );
			int slices = Divide( depth, 1 << depthBits );
			offset += (gobsWide * GobSize << heightBits + depthBits) * rows * slices;
		}

		_layerSize = descriptor.Layers > 1 ? AlignLayer( offset, tileGobs ) : offset;
		Size = _layerSize * descriptor.Layers;
	}

	public int AlignWidth( int width ) => Divide( width * _format.BlockSize, GobWidth ) * GobWidth / _format.BlockSize;

	public int GetDepth( int level ) => _levels[_first + level].Depth;

	public ulong GetAddress( int layer, int level, int slice = 0 )
	{
		ref readonly Level found = ref _levels[_first + level];
		return _descriptor.Address + (ulong)((long)layer * _layerSize + found.Offset + GetSliceOffset( found, slice ));
	}

	public int FindLevel( ulong address )
	{
		long offset = (long)(address - _descriptor.Address);
		if ( address < _descriptor.Address || offset >= _layerSize )
			return -1;

		int level = _last;
		while ( level >= _first && offset < _levels[level].Offset )
			level--;
		return level - _first;
	}

	private static int GetSliceOffset( in Level level, int z )
	{
		int block = (level.GobsWide * GobSize << level.HeightBits + level.DepthBits) * Divide( level.Height, GobHeight << level.HeightBits );
		return (z >> level.DepthBits) * block + ((z & (1 << level.DepthBits) - 1) << level.HeightBits) * GobSize;
	}

	private int AlignLayer( int size, int tileGobs )
	{
		int heightBits = _descriptor.BlockHeightBits;
		int depthBits = _descriptor.BlockDepthBits;
		if ( tileGobs < 2 )
		{
			int height = Divide( _descriptor.Height, _format.BlockHeight );
			while ( heightBits > 0 && height <= GobHeight << heightBits - 1 )
				heightBits--;
			while ( depthBits > 0 && _descriptor.Depth <= 1 << depthBits - 1 )
				depthBits--;
		}

		int alignment = tileGobs * GobSize << heightBits + depthBits;
		return size + alignment - 1 & -alignment;
	}

	private static int Divide( int value, int divisor ) => (value + divisor - 1) / divisor;

	public int GetDecodedSize( int layers )
	{
		int size = 0;
		for ( int i = _first; i <= _last; i++ )
			size += GetHostSize( i ) * layers * _levels[i].Depth;
		return size;
	}

	public byte[] Decode( ReadOnlySpan<byte> source, int layers )
	{
		byte[] result = ArrayPool<byte>.Shared.Rent( GetDecodedSize( layers ) );
		byte[] rows = _format.Conversion == TexelConversion.None ? null : ArrayPool<byte>.Shared.Rent( _levels[_first].Width * _levels[_first].Height * _format.BlockSize );
		int at = 0;
		for ( int i = _last; i >= _first; i-- )
		{
			ref readonly Level level = ref _levels[i];
			int hostSize = GetHostSize( i );
			int rowSize = level.Width * _format.BlockSize;
			for ( int layer = 0; layer < layers; layer++ )
			{
				for ( int z = 0; z < level.Depth; z++, at += hostSize )
				{
					Span<byte> target = result.AsSpan( at, hostSize );
					Span<byte> linear = rows is null ? target : rows.AsSpan( 0, rowSize * level.Height );
					ReadLevel( source, layer % _descriptor.Layers * _layerSize + level.Offset, level, z, linear );
					if ( rows is not null )
						TexelConverter.Convert( _format, linear, Math.Max( _descriptor.Width >> i, 1 ), Math.Max( _descriptor.Height >> i, 1 ), target );
				}
			}
		}

		if ( rows is not null )
			ArrayPool<byte>.Shared.Return( rows );
		return result;
	}

	private int GetHostSize( int level )
		=> Divide( Math.Max( _descriptor.Width >> level, 1 ), _format.HostBlockWidth )
			* Divide( Math.Max( _descriptor.Height >> level, 1 ), _format.HostBlockHeight ) * _format.HostBlockSize;

	private void ReadLevel( ReadOnlySpan<byte> source, int offset, in Level level, int z, Span<byte> target )
	{
		int rowSize = level.Width * _format.BlockSize;
		if ( !_descriptor.IsBlockLinear )
		{
			for ( int y = 0; y < level.Height; y++ )
				source.Slice( y * _descriptor.Pitch, rowSize ).CopyTo( target[(y * rowSize)..] );
			return;
		}

		int blockBits = level.HeightBits + level.DepthBits;
		int blockRow = level.GobsWide * GobSize << blockBits;
		int depthStart = GetSliceOffset( level, z );
		for ( int y = 0; y < level.Height; y++ )
		{
			int gob = y >> 3;
			int start = offset + depthStart + (gob >> level.HeightBits) * blockRow + (gob & (1 << level.HeightBits) - 1) * GobSize + ((y & 6) << 5 | (y & 1) << 4);
			Span<byte> row = target.Slice( y * rowSize, rowSize );
			int x = 0;
			for ( ; x + ChunkSize <= rowSize; x += ChunkSize )
			{
				ReadOnlySpan<byte> chunk = source.Slice( start + (x >> 6 << 9 + blockBits) + ((x & 32) << 3 | (x & 16) << 1), ChunkSize );
				Span<byte> cell = row.Slice( x, ChunkSize );
				BinaryPrimitives.WriteUInt64LittleEndian( cell, BinaryPrimitives.ReadUInt64LittleEndian( chunk ) );
				BinaryPrimitives.WriteUInt64LittleEndian( cell[8..], BinaryPrimitives.ReadUInt64LittleEndian( chunk[8..] ) );
			}

			if ( x < rowSize )
				source.Slice( start + (x >> 6 << 9 + blockBits) + ((x & 32) << 3 | (x & 16) << 1), rowSize - x ).CopyTo( row[x..] );
		}
	}
}
