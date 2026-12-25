using System.IO;
using System.Numerics;

namespace Emulotl.Switch;

public sealed partial class SliceDecoder
{
	private const int ChromaTokenTable = 3;

	private int ReadMacroblockType() => _parameters.IsCabac ? ReadCabacType() : _reader.ReadUnsigned();

	private int ReadPartType() => _parameters.IsCabac ? ReadCabacPartType() : _reader.ReadUnsigned();

	private bool ReadTransformFlag() => _parameters.IsCabac ? ReadCabacTransformFlag() : _reader.ReadFlag();

	private int ReadIntraMode() => _parameters.IsCabac ? ReadCabacIntraMode() : _reader.ReadFlag() ? -1 : _reader.Read( 3 );

	private int ReadChromaMode() => _parameters.IsCabac ? ReadCabacChromaMode() : _reader.ReadUnsigned();

	private int ReadQuantizerChange() => _parameters.IsCabac ? ReadCabacQuantizerChange() : _reader.ReadSigned();

	private int ReadPattern( bool isIntra )
	{
		if ( _parameters.IsCabac )
			return ReadCabacPattern();

		int code = _reader.ReadUnsigned();
		byte[] patterns = _parameters.HasChroma
			? isIntra ? CavlcTables.IntraPatterns : CavlcTables.InterPatterns
			: isIntra ? CavlcTables.IntraLumaPatterns : CavlcTables.InterLumaPatterns;
		if ( code >= patterns.Length )
			throw new InvalidDataException( "Invalid block pattern" );
		return patterns[code];
	}

	private int ReadReference( int list, int part, int count )
	{
		if ( count == 1 )
			return 0;

		int index = _parameters.IsCabac ? ReadCabacReference( list, part ) : count == 2 ? _reader.Read( 1 ) ^ 1 : _reader.ReadUnsigned();
		if ( index >= count )
			throw new InvalidDataException( "Invalid reference picture" );
		return index;
	}

	private int ReadCavlcBlock( BlockCategory category, int size, int plane, int x, int y )
	{
		int token = ReadToken( category, plane, x, y );
		int count = token >> 2;
		int ones = token & 3;
		if ( count == 0 )
			return 0;
		if ( count > size )
			throw new InvalidDataException( "Too many coefficients" );

		ReadLevels( count, ones );

		int zeros = 0;
		if ( count < size )
			zeros = CavlcTables.Read( _reader, (category == BlockCategory.ChromaConstant ? CavlcTables.ChromaZeros : CavlcTables.Zeros)[count - 1] );

		int place = zeros + count - 1;
		if ( place >= size )
			throw new InvalidDataException( "Too many coefficients" );
		for ( int i = 0; i < count; i++ )
		{
			_places[i] = (byte)place;
			int run = zeros > 0 && i < count - 1 ? CavlcTables.Read( _reader, CavlcTables.Runs[Math.Min( zeros, 7 ) - 1] ) : 0;
			zeros -= run;
			place -= run + 1;
			if ( zeros < 0 )
				throw new InvalidDataException( "Too many coefficients" );
		}

		return count;
	}

	private int ReadToken( BlockCategory category, int plane, int x, int y )
	{
		if ( category == BlockCategory.ChromaConstant )
			return CavlcTables.Read( _reader, CavlcTables.Tokens[ChromaTokenTable] );

		GetNeighbourCounts( plane, x, y, out int left, out int top );
		int expected = left < 0 ? Math.Max( top, 0 ) : top < 0 ? left : left + top + 1 >> 1;
		if ( expected < 8 )
			return CavlcTables.Read( _reader, CavlcTables.Tokens[expected < 2 ? 0 : expected < 4 ? 1 : 2] );

		int code = _reader.Read( 6 );
		return code == 3 ? 0 : code + 4;
	}

	private void ReadLevels( int count, int ones )
	{
		int suffixBits = count > 10 && ones < 3 ? 1 : 0;
		for ( int i = 0; i < count; i++ )
		{
			if ( i < ones )
			{
				_levels[i] = _reader.ReadFlag() ? -1 : 1;
				continue;
			}

			int prefix = BitOperations.LeadingZeroCount( _reader.Peek() );
			if ( prefix > 24 )
				throw new InvalidDataException( "Invalid coefficient" );
			_reader.Position += prefix + 1;
			int code = Math.Min( 15, prefix ) << suffixBits;
			int bits = prefix >= 15 ? prefix - 3 : prefix == 14 && suffixBits == 0 ? 4 : suffixBits;
			code += _reader.Read( bits );
			if ( prefix >= 15 && suffixBits == 0 )
				code += 15;
			if ( prefix >= 16 )
				code += (1 << prefix - 3) - 4096;
			if ( i == ones && ones < 3 )
				code += 2;

			int level = (code & 1) == 0 ? code + 2 >> 1 : -code - 1 >> 1;
			_levels[i] = level;
			if ( suffixBits == 0 )
				suffixBits = 1;
			if ( Math.Abs( level ) > 3 << suffixBits - 1 && suffixBits < 6 )
				suffixBits++;
		}
	}
}
