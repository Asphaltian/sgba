using System.IO;

namespace Emulotl.Switch;

public sealed partial class SliceDecoder
{
	private enum BlockCategory
	{
		LumaConstant,
		LumaRest,
		Luma,
		ChromaConstant,
		ChromaRest,
		LargeLuma,
	}

	private static readonly byte[] SmallScan = [0, 1, 4, 8, 5, 2, 3, 6, 9, 12, 13, 10, 7, 11, 14, 15];
	private static readonly byte[] LargeScan =
	[
		0, 1, 8, 16, 9, 2, 3, 10, 17, 24, 32, 25, 18, 11, 4, 5,
		12, 19, 26, 33, 40, 48, 41, 34, 27, 20, 13, 6, 7, 14, 21, 28,
		35, 42, 49, 56, 57, 50, 43, 36, 29, 22, 15, 23, 30, 37, 44, 51,
		58, 59, 52, 45, 38, 31, 39, 46, 53, 60, 61, 54, 47, 55, 62, 63,
	];

	private readonly int[] _levels = new int[64];
	private readonly byte[] _places = new byte[64];

	private void ReadResidual( int pattern, bool isIntra, bool isWhole, bool isLarge )
	{
		_grid.Patterns[_macroblock] = (byte)pattern;
		if ( pattern == 0 && !isWhole )
		{
			_hadQuantizerChange = false;
			_grid.Quantizers[_macroblock] = (byte)_quantizer;
			return;
		}

		int change = ReadQuantizerChange();
		if ( change is < -26 or > 25 )
			throw new InvalidDataException( "Invalid quantizer" );
		_hadQuantizerChange = change != 0;
		if ( change != 0 )
			SetQuantizer( (_quantizer + change + QuantizerCount) % QuantizerCount );
		_grid.Quantizers[_macroblock] = (byte)_quantizer;

		if ( isWhole )
			ReadWholeLuma( pattern );
		else
			ReadLuma( pattern, isIntra, isLarge );
		if ( pattern >> 4 != 0 )
			ReadChroma( pattern, isIntra );
	}

	private Span<byte> Counts => _grid.Counts.AsSpan( _macroblock * MacroblockGrid.CountsPerMacroblock, MacroblockGrid.CountsPerMacroblock );

	private void ReadWholeLuma( int pattern )
	{
		int[] constants = _constants;
		Array.Clear( constants );
		int count = ReadBlock( BlockCategory.LumaConstant, 16, 0, 0, 0 );
		for ( int i = 0; i < count; i++ )
			constants[SmallScan[_places[i]]] = _levels[i];
		if ( count > 0 )
		{
			_grid.ConstantFlags[_macroblock] |= 1;
			InverseTransform.TransformConstants( constants );
		}

		int coded = 0;
		for ( int block = 0; block < 16; block++ )
		{
			int x = BlockX[block];
			int y = BlockY[block];
			if ( (pattern & FullLumaPattern) != 0 && ReadSmallBlock( BlockCategory.LumaRest, 0, x, y, block * 16, 0, _quantizer ) > 0 )
				coded |= 1 << y * 4 + x;

			int constant = constants[y * 4 + x];
			if ( constant == 0 )
				continue;

			_coefficients[block * 16] = _dequantizer.ScaleLumaConstant( constant, _quantizer );
			coded |= 1 << y * 4 + x;
		}

		_grid.CodedBlocks[_macroblock] = (ushort)coded;
	}

	private void ReadLuma( int pattern, bool isIntra, bool isLarge )
	{
		int coded = 0;
		for ( int part = 0; part < 4; part++ )
		{
			if ( (pattern >> part & 1) == 0 )
				continue;

			if ( isLarge )
			{
				if ( ReadLargeBlock( part, isIntra ? 0 : 1 ) )
					coded |= 0x33 << (part & 1) * 2 + (part >> 1) * 8;
				continue;
			}

			for ( int block = part * 4; block < part * 4 + 4; block++ )
			{
				int x = BlockX[block];
				int y = BlockY[block];
				if ( ReadSmallBlock( BlockCategory.Luma, 0, x, y, block * 16, isIntra ? 0 : 3, _quantizer ) > 0 )
					coded |= 1 << y * 4 + x;
			}
		}

		_grid.CodedBlocks[_macroblock] = (ushort)coded;
	}

	private int ReadSmallBlock( BlockCategory category, int plane, int x, int y, int offset, int list, int quantizer )
	{
		int first = category == BlockCategory.Luma ? 0 : 1;
		int count = ReadBlock( category, 16 - first, plane, x, y );
		Counts[plane == 0 ? y * 4 + x : 12 + plane * 4 + y * 2 + x] = (byte)count;
		for ( int i = 0; i < count; i++ )
		{
			int position = SmallScan[_places[i] + first];
			_coefficients[offset + position] = _dequantizer.ScaleSmall( _levels[i], list, quantizer, position );
		}

		return count;
	}

	private bool ReadLargeBlock( int part, int list )
	{
		int x = (part & 1) * 2;
		int y = part & 2;
		int offset = part * 64;
		Span<byte> counts = Counts;
		if ( _parameters.IsCabac )
		{
			int count = ReadBlock( BlockCategory.LargeLuma, 64, 0, x, y );
			counts[y * 4 + x] = counts[y * 4 + x + 1] = counts[y * 4 + x + 4] = counts[y * 4 + x + 5] = (byte)count;
			for ( int i = 0; i < count; i++ )
				StoreLarge( offset, _places[i], _levels[i], list );
			return count > 0;
		}

		int total = 0;
		for ( int block = 0; block < 4; block++ )
		{
			int blockX = x + (block & 1);
			int blockY = y + (block >> 1);
			int count = ReadBlock( BlockCategory.Luma, 16, 0, blockX, blockY );
			counts[blockY * 4 + blockX] = (byte)count;
			total += count;
			for ( int i = 0; i < count; i++ )
				StoreLarge( offset, _places[i] * 4 + block, _levels[i], list );
		}

		return total > 0;
	}

	private void StoreLarge( int offset, int place, int level, int list )
	{
		int position = LargeScan[place];
		_coefficients[offset + position] = _dequantizer.ScaleLarge( level, list, _quantizer, position );
	}

	private void ReadChroma( int pattern, bool isIntra )
	{
		Span<int> values = stackalloc int[4];
		for ( int plane = 1; plane < 3; plane++ )
		{
			int count = ReadBlock( BlockCategory.ChromaConstant, 4, plane, 0, 0 );
			if ( count == 0 )
				continue;

			_grid.ConstantFlags[_macroblock] |= (byte)(1 << plane);
			values.Clear();
			for ( int i = 0; i < count; i++ )
				values[_places[i]] = _levels[i];

			int list = (isIntra ? 0 : 3) + plane;
			int quantizer = plane == 1 ? _chromaQuantizer1 : _chromaQuantizer2;
			int sum = values[0] + values[1];
			int difference = values[0] - values[1];
			int lowerSum = values[2] + values[3];
			int lowerDifference = values[2] - values[3];
			int offset = ChromaBlocks + (plane - 1) * ChromaPlaneSize;
			_coefficients[offset] = _dequantizer.ScaleChromaConstant( sum + lowerSum, list, quantizer );
			_coefficients[offset + 16] = _dequantizer.ScaleChromaConstant( difference + lowerDifference, list, quantizer );
			_coefficients[offset + 32] = _dequantizer.ScaleChromaConstant( sum - lowerSum, list, quantizer );
			_coefficients[offset + 48] = _dequantizer.ScaleChromaConstant( difference - lowerDifference, list, quantizer );
		}

		if ( (pattern & 0x20) == 0 )
			return;

		for ( int plane = 1; plane < 3; plane++ )
		{
			int first = ChromaBlocks + (plane - 1) * ChromaPlaneSize;
			int list = (isIntra ? 0 : 3) + plane;
			int quantizer = plane == 1 ? _chromaQuantizer1 : _chromaQuantizer2;
			for ( int block = 0; block < 4; block++ )
				ReadSmallBlock( BlockCategory.ChromaRest, plane, block & 1, block >> 1, first + block * 16, list, quantizer );
		}
	}

	private int ReadBlock( BlockCategory category, int size, int plane, int x, int y )
		=> _parameters.IsCabac ? ReadCabacBlock( category, size, plane, x, y ) : ReadCavlcBlock( category, size, plane, x, y );

	private void GetNeighbourCounts( int plane, int x, int y, out int left, out int top )
	{
		int first = plane == 0 ? 0 : 12 + plane * 4;
		int width = plane == 0 ? 4 : 2;
		byte[] counts = _grid.Counts;
		int own = _macroblock * MacroblockGrid.CountsPerMacroblock + first;
		left = x > 0 ? counts[own + y * width + x - 1]
			: _left < 0 ? -1 : counts[_left * MacroblockGrid.CountsPerMacroblock + first + y * width + width - 1];
		top = y > 0 ? counts[own + (y - 1) * width + x]
			: _top < 0 ? -1 : counts[_top * MacroblockGrid.CountsPerMacroblock + first + (width - 1) * width + x];
	}
}
