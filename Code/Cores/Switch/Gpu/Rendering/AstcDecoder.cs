using System.Buffers.Binary;

namespace Emulotl.Switch;

public static class AstcDecoder
{
	public const int BlockSize = 16;
	public const int LargestBlock = 12 * 12;

	private const int LevelCount = 21;
	private const int WeightLevelCount = 12;
	private const int LowestColorLevel = 4;
	private const int LargestWeightCount = 64;
	private const int FewestWeightBits = 24;
	private const int MostWeightBits = 96;
	private const int ChannelCount = 4;
	private const int WeightStride = LargestBlock * 2;
	private const uint ErrorColor = 0xFFFF00FF;
	private const int VoidExtent = 0x1FC;

	private readonly struct Level( int bits, bool hasTrits, bool hasQuints )
	{
		public readonly int Bits = bits;
		public readonly bool HasTrits = hasTrits;
		public readonly bool HasQuints = hasQuints;

		public int CountBits( int values ) => values * Bits + (HasTrits ? (values * 8 + 4) / 5 : HasQuints ? (values * 7 + 2) / 3 : 0);
	}

	private struct BlockBits( ulong low, ulong high )
	{
		private readonly ulong _low = low;
		private readonly ulong _high = high;
		private int _at;

		public int Read( int count )
		{
			int value = Peek( _at, count );
			_at += count;
			return value;
		}

		public readonly int Peek( int at, int count )
		{
			ulong value = at >= 64 ? _high >> at - 64 : at == 0 ? _low : _low >> at | _high << 64 - at;
			return (int)(value & (1u << count) - 1);
		}

		public void Seek( int at ) => _at = at;
	}

	private static readonly Level[] Levels =
	[
		new( 1, false, false ), new( 0, true, false ), new( 2, false, false ), new( 0, false, true ), new( 1, true, false ), new( 3, false, false ), new( 1, false, true ),
		new( 2, true, false ), new( 4, false, false ), new( 2, false, true ), new( 3, true, false ), new( 5, false, false ), new( 3, false, true ), new( 4, true, false ),
		new( 6, false, false ), new( 4, false, true ), new( 5, true, false ), new( 7, false, false ), new( 5, false, true ), new( 6, true, false ), new( 8, false, false ),
	];

	private static readonly byte[] Trits = BuildTrits();
	private static readonly byte[] Quints = BuildQuints();
	private static readonly byte[][] Colors = BuildColors();
	private static readonly byte[][] Weights = BuildWeights();

	public static void Decode( ReadOnlySpan<byte> source, int blockWidth, int blockHeight, Span<uint> target )
	{
		if ( !TryDecode( source, blockWidth, blockHeight, target[..(blockWidth * blockHeight)] ) )
			target[..(blockWidth * blockHeight)].Fill( ErrorColor );
	}

	private static bool TryDecode( ReadOnlySpan<byte> source, int blockWidth, int blockHeight, Span<uint> target )
	{
		ulong low = BinaryPrimitives.ReadUInt64LittleEndian( source );
		ulong high = BinaryPrimitives.ReadUInt64LittleEndian( source[8..] );
		int mode = (int)(low & 0x7FF);
		if ( (mode & 0x1FF) == VoidExtent )
		{
			if ( (mode & 0x200) != 0 )
				return false;

			target.Fill( (uint)(high >> 8 & 0xFF | (high >> 24 & 0xFF) << 8 | (high >> 40 & 0xFF) << 16 | high >> 56 << 24) );
			return true;
		}

		if ( !TryReadMode( mode, out int gridWidth, out int gridHeight, out int weightLevel, out bool isDual ) || gridWidth > blockWidth || gridHeight > blockHeight )
			return false;

		int planes = isDual ? 2 : 1;
		int weightCount = gridWidth * gridHeight * planes;
		int weightBits = Levels[weightLevel].CountBits( weightCount );
		int partitions = (int)(low >> 11 & 3) + 1;
		if ( weightCount > LargestWeightCount || weightBits is < FewestWeightBits or > MostWeightBits || partitions == 4 && isDual )
			return false;

		BlockBits bits = new( low, high );
		Span<int> modes = stackalloc int[4];
		int end = 128 - weightBits;
		int start = 17;
		int seed = 0;
		if ( partitions == 1 )
		{
			modes[0] = bits.Peek( 13, 4 );
		}
		else
		{
			start = 29;
			seed = bits.Peek( 13, 10 );
			ReadModes( bits, partitions, modes, ref end );
		}

		int channel = -1;
		if ( isDual )
		{
			end -= 2;
			channel = bits.Peek( end, 2 );
		}

		int valueCount = 0;
		for ( int i = 0; i < partitions; i++ )
			valueCount += (modes[i] >> 2) * 2 + 2;
		if ( valueCount > 18 )
			return false;

		int level = LevelCount - 1;
		while ( level >= LowestColorLevel && Levels[level].CountBits( valueCount ) > end - start )
			level--;
		if ( level < LowestColorLevel )
			return false;

		Span<int> values = stackalloc int[24];
		bits.Seek( start );
		ReadSequence( ref bits, level, valueCount, Colors[level], values );

		Span<int> ends = stackalloc int[4 * 2 * ChannelCount];
		int next = 0;
		for ( int i = 0; i < partitions; i++ )
		{
			if ( !TryReadEnds( modes[i], values[next..], ends[(i * 2 * ChannelCount)..] ) )
				return false;
			next += (modes[i] >> 2) * 2 + 2;
		}

		Span<int> grid = stackalloc int[LargestWeightCount + 32];
		grid.Clear();
		BlockBits weightStream = new( ReverseBits( high ), ReverseBits( low ) );
		ReadSequence( ref weightStream, weightLevel, weightCount, Weights[weightLevel], grid );
		Span<int> weights = stackalloc int[WeightStride];
		for ( int plane = 0; plane < planes; plane++ )
			Spread( grid[plane..], planes, gridWidth, gridHeight, blockWidth, blockHeight, weights[(plane * LargestBlock)..] );

		Blend( ends, weights, seed, partitions, channel, blockWidth, blockHeight, target );
		return true;
	}

	private static bool TryReadMode( int mode, out int width, out int height, out int level, out bool isDual )
	{
		width = 0;
		height = 0;
		int range = mode >> 4 & 1;
		int a = mode >> 5 & 3;
		int b = mode >> 7 & 3;
		bool isPrecise = (mode & 0x200) != 0;
		isDual = (mode & 0x400) != 0;
		if ( (mode & 3) != 0 )
		{
			range |= (mode & 3) << 1;
			(width, height) = (mode >> 2 & 3) switch
			{
				0 => (b + 4, a + 2),
				1 => (b + 8, a + 2),
				2 => (a + 2, b + 8),
				_ when (b & 2) != 0 => ((b & 1) + 2, a + 2),
				_ => (a + 2, (b & 1) + 6),
			};
		}
		else
		{
			range |= (mode >> 2 & 3) << 1;
			switch ( b )
			{
				case 0:
					(width, height) = (12, a + 2);
					break;
				case 1:
					(width, height) = (a + 2, 12);
					break;
				case 2:
					(width, height) = (a + 6, (mode >> 9 & 3) + 6);
					isPrecise = false;
					isDual = false;
					break;
				default:
					(width, height) = a switch
					{
						0 => (6, 10),
						1 => (10, 6),
						_ => (0, 0),
					};
					break;
			}
		}

		level = range - 2 + (isPrecise ? WeightLevelCount / 2 : 0);
		return range >= 2 && width != 0;
	}

	private static void ReadModes( BlockBits bits, int partitions, Span<int> modes, ref int end )
	{
		int packed = bits.Peek( 23, 6 );
		int group = packed & 3;
		packed >>= 2;
		if ( group == 0 )
		{
			modes[..partitions].Fill( packed );
			return;
		}

		int extra = partitions * 3 - 4;
		end -= extra;
		packed |= bits.Peek( end, extra ) << 4;
		for ( int i = 0; i < partitions; i++ )
			modes[i] = group - 1 + (packed >> i & 1) << 2 | packed >> partitions + i * 2 & 3;
	}

	private static void ReadSequence( ref BlockBits bits, int levelIndex, int count, byte[] table, Span<int> values )
	{
		Level level = Levels[levelIndex];
		int size = level.Bits;
		int group = level.HasTrits ? 5 : level.HasQuints ? 3 : 1;
		Span<int> parts = stackalloc int[5];
		for ( int i = 0; i < count; i += group )
		{
			int used = Math.Min( group, count - i );
			int packed = 0;
			int shift = 0;
			parts.Clear();
			for ( int j = 0; j < used; j++ )
			{
				parts[j] = bits.Read( size );
				int extra = level.HasTrits ? (j & 1) == 0 && j != 0 ? 1 : 2 : level.HasQuints ? j == 0 ? 3 : 2 : 0;
				packed |= bits.Read( extra ) << shift;
				shift += extra;
			}

			for ( int j = 0; j < used; j++ )
			{
				int digit = level.HasTrits ? Trits[packed * 5 + j] : level.HasQuints ? Quints[packed * 3 + j] : 0;
				values[i + j] = table[digit << size | parts[j]];
			}
		}
	}

	private static bool TryReadEnds( int mode, Span<int> v, Span<int> ends )
	{
		switch ( mode )
		{
			case 0:
				SetEnds( ends, v[0], v[0], v[0], 255, v[1], v[1], v[1], 255 );
				return true;
			case 1:
			{
				int first = v[0] >> 2 | v[1] & 0xC0;
				int second = first + (v[1] & 0x3F);
				SetEnds( ends, first, first, first, 255, second, second, second, 255 );
				return true;
			}
			case 4:
				SetEnds( ends, v[0], v[0], v[0], v[2], v[1], v[1], v[1], v[3] );
				return true;
			case 5:
				TransferBit( ref v[1], ref v[0] );
				TransferBit( ref v[3], ref v[2] );
				SetEnds( ends, v[0], v[0], v[0], v[2], v[0] + v[1], v[0] + v[1], v[0] + v[1], v[2] + v[3] );
				return true;
			case 6:
			case 10:
				SetEnds( ends, v[0] * v[3] >> 8, v[1] * v[3] >> 8, v[2] * v[3] >> 8, mode == 6 ? 255 : v[4], v[0], v[1], v[2], mode == 6 ? 255 : v[5] );
				return true;
			case 8:
			case 12:
			{
				int first = mode == 8 ? 255 : v[6];
				int second = mode == 8 ? 255 : v[7];
				if ( v[1] + v[3] + v[5] >= v[0] + v[2] + v[4] )
					SetEnds( ends, v[0], v[2], v[4], first, v[1], v[3], v[5], second );
				else
					SetContracted( ends, v[1], v[3], v[5], second, v[0], v[2], v[4], first );
				return true;
			}
			case 9:
			case 13:
			{
				TransferBit( ref v[1], ref v[0] );
				TransferBit( ref v[3], ref v[2] );
				TransferBit( ref v[5], ref v[4] );
				int first = 255;
				int second = 255;
				if ( mode == 13 )
				{
					TransferBit( ref v[7], ref v[6] );
					first = v[6];
					second = v[6] + v[7];
				}

				if ( v[1] + v[3] + v[5] >= 0 )
					SetEnds( ends, v[0], v[2], v[4], first, v[0] + v[1], v[2] + v[3], v[4] + v[5], second );
				else
					SetContracted( ends, v[0] + v[1], v[2] + v[3], v[4] + v[5], second, v[0], v[2], v[4], first );
				return true;
			}
			default:
				return false;
		}
	}

	private static void TransferBit( ref int offset, ref int value )
	{
		value = value >> 1 | offset & 0x80;
		offset = offset >> 1 & 0x3F;
		if ( (offset & 0x20) != 0 )
			offset -= 0x40;
	}

	private static void SetContracted( Span<int> ends, int r0, int g0, int b0, int a0, int r1, int g1, int b1, int a1 )
		=> SetEnds( ends, r0 + b0 >> 1, g0 + b0 >> 1, b0, a0, r1 + b1 >> 1, g1 + b1 >> 1, b1, a1 );

	private static void SetEnds( Span<int> ends, int r0, int g0, int b0, int a0, int r1, int g1, int b1, int a1 )
	{
		ends[0] = Widen( r0 );
		ends[1] = Widen( g0 );
		ends[2] = Widen( b0 );
		ends[3] = Widen( a0 );
		ends[4] = Widen( r1 );
		ends[5] = Widen( g1 );
		ends[6] = Widen( b1 );
		ends[7] = Widen( a1 );
	}

	private static int Widen( int value ) => Math.Clamp( value, 0, 255 ) * 257;

	private static void Spread( ReadOnlySpan<int> grid, int step, int gridWidth, int gridHeight, int blockWidth, int blockHeight, Span<int> weights )
	{
		if ( gridWidth == blockWidth && gridHeight == blockHeight )
		{
			for ( int i = 0; i < blockWidth * blockHeight; i++ )
				weights[i] = grid[i * step];
			return;
		}

		int scaleX = (1024 + blockWidth / 2) / (blockWidth - 1) * (gridWidth - 1);
		int scaleY = (1024 + blockHeight / 2) / (blockHeight - 1) * (gridHeight - 1);
		int row = gridWidth * step;
		for ( int y = 0; y < blockHeight; y++ )
		{
			int gridY = scaleY * y + 32 >> 6;
			int partY = gridY & 15;
			int start = (gridY >> 4) * row;
			for ( int x = 0; x < blockWidth; x++ )
			{
				int gridX = scaleX * x + 32 >> 6;
				int partX = gridX & 15;
				int at = start + (gridX >> 4) * step;
				int both = partX * partY + 8 >> 4;
				int sum = grid[at] * (16 - partX - partY + both);
				if ( partX != 0 )
					sum += grid[at + step] * (partX - both);
				if ( partY != 0 )
					sum += grid[at + row] * (partY - both);
				if ( both != 0 )
					sum += grid[at + row + step] * both;
				weights[y * blockWidth + x] = sum + 8 >> 4;
			}
		}
	}

	private static void Blend( ReadOnlySpan<int> ends, ReadOnlySpan<int> weights, int seed, int partitions, int channel, int blockWidth, int blockHeight, Span<uint> target )
	{
		PartitionPattern pattern = partitions > 1 ? new PartitionPattern( seed, partitions, blockWidth * blockHeight < 31 ) : default;
		for ( int y = 0, i = 0; y < blockHeight; y++ )
		{
			for ( int x = 0; x < blockWidth; x++, i++ )
			{
				ReadOnlySpan<int> pair = ends.Slice( partitions > 1 ? pattern.Select( x, y ) * 2 * ChannelCount : 0, 2 * ChannelCount );
				int weight = weights[i];
				uint color = Mix( pair[0], pair[4], weight ) | Mix( pair[1], pair[5], weight ) << 8 | Mix( pair[2], pair[6], weight ) << 16 | Mix( pair[3], pair[7], weight ) << 24;
				if ( channel >= 0 )
				{
					int shift = channel * 8;
					color = color & ~(0xFFu << shift) | Mix( pair[channel], pair[channel + ChannelCount], weights[LargestBlock + i] ) << shift;
				}

				target[i] = color;
			}
		}
	}

	private static uint Mix( int first, int second, int weight )
	{
		uint value = (uint)(first * (64 - weight) + second * weight + 32) >> 6;
		return value * 255 + 0x8000 >> 16;
	}

	private readonly struct PartitionPattern
	{
		private readonly int _count;
		private readonly int _shift;
		private readonly uint _hash;
		private readonly int _x0;
		private readonly int _y0;
		private readonly int _x1;
		private readonly int _y1;
		private readonly int _x2;
		private readonly int _y2;
		private readonly int _x3;
		private readonly int _y3;

		public PartitionPattern( int seed, int count, bool isSmall )
		{
			_count = count;
			_shift = isSmall ? 1 : 0;
			seed += (count - 1) * 1024;
			_hash = Hash( (uint)seed );
			int first = (seed & 1) != 0 ? (seed & 2) != 0 ? 4 : 5 : count == 3 ? 6 : 5;
			int second = (seed & 1) != 0 ? count == 3 ? 6 : 5 : (seed & 2) != 0 ? 4 : 5;
			_x0 = Square( 0 ) >> first;
			_y0 = Square( 4 ) >> second;
			_x1 = Square( 8 ) >> first;
			_y1 = Square( 12 ) >> second;
			_x2 = Square( 16 ) >> first;
			_y2 = Square( 20 ) >> second;
			_x3 = Square( 24 ) >> first;
			_y3 = Square( 28 ) >> second;
		}

		private int Square( int shift )
		{
			int value = (int)(_hash >> shift & 15);
			return value * value;
		}

		private static uint Hash( uint value )
		{
			value ^= value >> 15;
			value -= value << 17;
			value += value << 7;
			value += value << 4;
			value ^= value >> 5;
			value += value << 16;
			value ^= value >> 7;
			value ^= value >> 3;
			value ^= value << 6;
			value ^= value >> 17;
			return value;
		}

		public int Select( int x, int y )
		{
			x <<= _shift;
			y <<= _shift;
			int a = _x0 * x + _y0 * y + (int)(_hash >> 14) & 0x3F;
			int b = _x1 * x + _y1 * y + (int)(_hash >> 10) & 0x3F;
			int c = _count < 3 ? 0 : _x2 * x + _y2 * y + (int)(_hash >> 6) & 0x3F;
			int d = _count < 4 ? 0 : _x3 * x + _y3 * y + (int)(_hash >> 2) & 0x3F;
			if ( a >= b && a >= c && a >= d )
				return 0;
			if ( b >= c && b >= d )
				return 1;
			return c >= d ? 2 : 3;
		}
	}

	private static ulong ReverseBits( ulong value )
	{
		value = value >> 1 & 0x5555555555555555 | (value & 0x5555555555555555) << 1;
		value = value >> 2 & 0x3333333333333333 | (value & 0x3333333333333333) << 2;
		value = value >> 4 & 0x0F0F0F0F0F0F0F0F | (value & 0x0F0F0F0F0F0F0F0F) << 4;
		return BinaryPrimitives.ReverseEndianness( value );
	}

	private static byte[] BuildTrits()
	{
		byte[] result = new byte[256 * 5];
		for ( int i = 0; i < 256; i++ )
		{
			Span<byte> digits = result.AsSpan( i * 5, 5 );
			int rest = i & 31;
			if ( (i >> 2 & 7) == 7 )
			{
				rest = i >> 3 & 0x1C | i & 3;
				digits[3] = digits[4] = 2;
			}
			else if ( (i >> 5 & 3) == 3 )
			{
				digits[4] = 2;
				digits[3] = (byte)(i >> 7);
			}
			else
			{
				digits[4] = (byte)(i >> 7);
				digits[3] = (byte)(i >> 5 & 3);
			}

			if ( (rest & 3) == 3 )
			{
				digits[2] = 2;
				digits[1] = (byte)(rest >> 4);
				digits[0] = (byte)(rest >> 2 & 2 | rest >> 2 & ~(rest >> 3) & 1);
			}
			else if ( (rest >> 2 & 3) == 3 )
			{
				digits[2] = digits[1] = 2;
				digits[0] = (byte)(rest & 3);
			}
			else
			{
				digits[2] = (byte)(rest >> 4);
				digits[1] = (byte)(rest >> 2 & 3);
				digits[0] = (byte)(rest & 2 | rest & ~(rest >> 1) & 1);
			}
		}

		return result;
	}

	private static byte[] BuildQuints()
	{
		byte[] result = new byte[128 * 3];
		for ( int i = 0; i < 128; i++ )
		{
			Span<byte> digits = result.AsSpan( i * 3, 3 );
			bool isHigh = (i >> 1 & 3) == 3;
			if ( isHigh && i >> 5 == 0 )
			{
				int low = i & 1;
				digits[2] = (byte)(low << 2 | (i >> 4 & ~low & 1) << 1 | i >> 3 & ~low & 1);
				digits[1] = digits[0] = 4;
				continue;
			}

			int rest = isHigh ? i & 0x18 | (~i >> 5 & 3) << 1 | i & 1 : i & 31;
			digits[2] = (byte)(isHigh ? 4 : i >> 5);
			bool isTop = (rest & 7) == 5;
			digits[1] = (byte)(isTop ? 4 : rest >> 3);
			digits[0] = (byte)(isTop ? rest >> 3 : rest & 7);
		}

		return result;
	}

	private static byte[][] BuildColors()
	{
		byte[][] result = new byte[LevelCount][];
		for ( int i = LowestColorLevel; i < LevelCount; i++ )
		{
			Level level = Levels[i];
			int digits = level.HasTrits ? 3 : level.HasQuints ? 5 : 1;
			result[i] = new byte[digits << level.Bits];
			for ( int j = 0; j < result[i].Length; j++ )
				result[i][j] = (byte)WidenColor( level, j & (1 << level.Bits) - 1, j >> level.Bits );
		}

		return result;
	}

	private static int WidenColor( Level level, int value, int digit )
	{
		if ( !level.HasTrits && !level.HasQuints )
			return Repeat( value, level.Bits, 8 );

		int high = value >> 1;
		(int scale, int pattern) = (level.HasTrits, level.Bits) switch
		{
			(true, 1) => (204, 0),
			(true, 2) => (93, high * 0x116),
			(true, 3) => (44, high * 0x85),
			(true, 4) => (22, high * 0x41),
			(true, 5) => (11, high << 5 | high >> 2),
			(true, _) => (5, high << 4 | high >> 4),
			(false, 1) => (113, 0),
			(false, 2) => (54, high * 0x10C),
			(false, 3) => (26, high << 7 | high << 1 | high >> 1),
			(false, 4) => (13, high << 6 | high >> 1),
			_ => (6, high << 5 | high >> 3),
		};
		int mask = (value & 1) != 0 ? 0x1FF : 0;
		int result = digit * scale + pattern ^ mask;
		return mask & 0x80 | result >> 2;
	}

	private static byte[][] BuildWeights()
	{
		byte[][] result = new byte[WeightLevelCount][];
		for ( int i = 0; i < WeightLevelCount; i++ )
		{
			Level level = Levels[i];
			int digits = level.HasTrits ? 3 : level.HasQuints ? 5 : 1;
			result[i] = new byte[digits << level.Bits];
			for ( int j = 0; j < result[i].Length; j++ )
			{
				int weight = WidenWeight( level, j & (1 << level.Bits) - 1, j >> level.Bits );
				result[i][j] = (byte)(weight > 32 ? weight + 1 : weight);
			}
		}

		return result;
	}

	private static int WidenWeight( Level level, int value, int digit )
	{
		if ( !level.HasTrits && !level.HasQuints )
			return Repeat( value, level.Bits, 6 );
		if ( level.Bits == 0 )
			return level.HasTrits ? (digit * 63 + 1) / 2 : (digit * 63 + 2) / 4;

		int high = value >> 1;
		(int scale, int pattern) = (level.HasTrits, level.Bits) switch
		{
			(true, 1) => (50, 0),
			(true, 2) => (23, high * 0x45),
			(true, _) => (11, high * 0x21),
			(false, 1) => (28, 0),
			_ => (13, high * 0x42),
		};
		int mask = (value & 1) != 0 ? 0x7F : 0;
		int result = digit * scale + pattern ^ mask;
		return mask & 0x20 | result >> 2;
	}

	private static int Repeat( int value, int bits, int width )
	{
		int result = 0;
		for ( int shift = width - bits; shift > -bits; shift -= bits )
			result |= shift >= 0 ? value << shift : value >> -shift;
		return result;
	}
}
