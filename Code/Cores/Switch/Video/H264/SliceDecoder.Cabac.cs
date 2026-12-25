using System.IO;

namespace Emulotl.Switch;

public sealed partial class SliceDecoder
{
	private const int CodedContext = 85;
	private const int ChangeLimit = 104;

	private static readonly short[] SignificantContexts = [105, 120, 134, 149, 152, 402];
	private static readonly short[] LastContexts = [166, 181, 195, 210, 213, 417];
	private static readonly short[] LevelContexts = [227, 237, 247, 257, 266, 426];

	private static readonly byte[] LargeSignificantOffsets =
	[
		0, 1, 2, 3, 4, 5, 5, 4, 4, 3, 3, 4, 4, 4, 5, 5,
		4, 4, 4, 4, 3, 3, 6, 7, 7, 7, 8, 9, 10, 9, 8, 7,
		7, 6, 11, 12, 13, 11, 6, 7, 8, 9, 14, 10, 9, 8, 6, 11,
		12, 13, 11, 6, 9, 14, 10, 9, 11, 12, 13, 11, 14, 10, 12,
	];

	private static readonly byte[] LargeLastOffsets =
	[
		0, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1,
		2, 2, 2, 2, 2, 2, 2, 2, 2, 2, 2, 2, 2, 2, 2, 2,
		3, 3, 3, 3, 3, 3, 3, 3, 4, 4, 4, 4, 4, 4, 4, 4,
		5, 5, 5, 5, 6, 6, 6, 6, 7, 7, 7, 7, 8, 8, 8,
	];

	private bool HasKind( int macroblock, MacroblockKind kind ) => macroblock >= 0 && (_grid.Kinds[macroblock] & kind) != 0;

	private bool LacksKind( int macroblock, MacroblockKind kind ) => macroblock >= 0 && (_grid.Kinds[macroblock] & kind) == 0;

	private static int ToInt( bool value ) => value ? 1 : 0;

	private bool ReadSkipFlag()
	{
		int context = (IsForward ? 11 : 24) + ToInt( LacksKind( _left, MacroblockKind.Skipped ) ) + ToInt( LacksKind( _top, MacroblockKind.Skipped ) );
		return _cabac.Decode( context ) != 0;
	}

	private int ReadCabacType() => _header.Kind switch
	{
		SliceKind.Intra => ReadIntraType( 3, true ),
		SliceKind.Forward => ReadForwardType(),
		_ => ReadBidirectionalType(),
	};

	private int ReadIntraType( int context, bool isIntraSlice )
	{
		int wide = ToInt( isIntraSlice );
		if ( isIntraSlice )
		{
			int neighbours = ToInt( LacksKind( _left, MacroblockKind.IntraSmall ) ) + ToInt( LacksKind( _top, MacroblockKind.IntraSmall ) );
			if ( _cabac.Decode( context + neighbours ) == 0 )
				return 0;
			context += 2;
		}
		else if ( _cabac.Decode( context ) == 0 )
		{
			return 0;
		}

		if ( _cabac.DecodeEnd() )
			return RawType;

		int type = 1 + 12 * _cabac.Decode( context + 1 );
		if ( _cabac.Decode( context + 2 ) != 0 )
			type += 4 + 4 * _cabac.Decode( context + 2 + wide );
		type += 2 * _cabac.Decode( context + 3 + wide );
		return type + _cabac.Decode( context + 3 + 2 * wide );
	}

	private int ReadForwardType()
	{
		if ( _cabac.Decode( 14 ) != 0 )
			return 5 + ReadIntraType( 17, false );
		return _cabac.Decode( 15 ) == 0 ? 3 * _cabac.Decode( 16 ) : 2 - _cabac.Decode( 17 );
	}

	private int ReadBidirectionalType()
	{
		const int Context = 27;
		int neighbours = ToInt( LacksKind( _left, MacroblockKind.Direct ) ) + ToInt( LacksKind( _top, MacroblockKind.Direct ) );
		if ( _cabac.Decode( Context + neighbours ) == 0 )
			return 0;
		if ( _cabac.Decode( Context + 3 ) == 0 )
			return 1 + _cabac.Decode( Context + 5 );

		int bits = _cabac.Decode( Context + 4 );
		for ( int i = 0; i < 3; i++ )
			bits = bits << 1 | _cabac.Decode( Context + 5 );
		switch ( bits )
		{
			case < 8:
				return bits + 3;
			case 13:
				return 23 + ReadIntraType( 32, false );
			case 14:
				return 11;
			case 15:
				return 22;
			default:
				return (bits << 1 | _cabac.Decode( Context + 5 )) - 4;
		}
	}

	private int ReadCabacPartType()
	{
		if ( IsForward )
		{
			if ( _cabac.Decode( 21 ) != 0 )
				return 0;
			return _cabac.Decode( 22 ) == 0 ? 1 : 3 - _cabac.Decode( 23 );
		}

		if ( _cabac.Decode( 36 ) == 0 )
			return 0;
		if ( _cabac.Decode( 37 ) == 0 )
			return 1 + _cabac.Decode( 39 );

		int type = 3;
		if ( _cabac.Decode( 38 ) != 0 )
		{
			if ( _cabac.Decode( 39 ) != 0 )
				return 11 + _cabac.Decode( 39 );
			type = 7;
		}

		type += 2 * _cabac.Decode( 39 );
		return type + _cabac.Decode( 39 );
	}

	private bool ReadCabacTransformFlag()
		=> _cabac.Decode( 399 + ToInt( HasKind( _left, MacroblockKind.LargeTransform ) ) + ToInt( HasKind( _top, MacroblockKind.LargeTransform ) ) ) != 0;

	private int ReadCabacIntraMode()
	{
		if ( _cabac.Decode( 68 ) != 0 )
			return -1;
		int mode = _cabac.Decode( 69 );
		mode |= _cabac.Decode( 69 ) << 1;
		return mode | _cabac.Decode( 69 ) << 2;
	}

	private int ReadCabacChromaMode()
	{
		int neighbours = ToInt( _left >= 0 && _grid.ChromaModes[_left] != 0 ) + ToInt( _top >= 0 && _grid.ChromaModes[_top] != 0 );
		if ( _cabac.Decode( 64 + neighbours ) == 0 )
			return 0;
		if ( _cabac.Decode( 67 ) == 0 )
			return 1;
		return 2 + _cabac.Decode( 67 );
	}

	private int ReadCabacPattern()
	{
		int left = _left < 0 ? FullLumaPattern : _grid.Patterns[_left];
		int top = _top < 0 ? FullLumaPattern : _grid.Patterns[_top];
		int pattern = 0;
		for ( int part = 0; part < 4; part++ )
		{
			int before = (part & 1) != 0 ? pattern >> part - 1 : left >> part + 1;
			int above = (part & 2) != 0 ? pattern >> part - 2 : top >> part + 2;
			pattern |= _cabac.Decode( 73 + (~before & 1) + 2 * (~above & 1) ) << part;
		}

		if ( !_parameters.HasChroma )
			return pattern;

		int chromaLeft = left >> 4;
		int chromaTop = top >> 4;
		if ( _cabac.Decode( 77 + ToInt( chromaLeft != 0 ) + 2 * ToInt( chromaTop != 0 ) ) == 0 )
			return pattern;
		return pattern | 16 << _cabac.Decode( 81 + ToInt( chromaLeft == 2 ) + 2 * ToInt( chromaTop == 2 ) );
	}

	private int ReadCabacQuantizerChange()
	{
		int context = ToInt( _hadQuantizerChange );
		int value = 0;
		while ( _cabac.Decode( 60 + context ) != 0 )
		{
			context = 2 + (context >> 1);
			if ( ++value > ChangeLimit )
				throw new InvalidDataException( "Invalid quantizer" );
		}

		return (value & 1) != 0 ? value + 1 >> 1 : -(value >> 1);
	}

	private int ReadCabacReference( int list, int part )
	{
		int stride = _grid.Width * 2;
		int position = (_line * 2 + (part >> 1)) * stride + _column * 2 + (part & 1);
		bool[] later = _grid.HasLaterReference[list];
		bool hasLeft = ((part & 1) != 0 || _left >= 0) && later[position - 1];
		bool hasTop = ((part & 2) != 0 || _top >= 0) && later[position - stride];
		int context = ToInt( hasLeft ) + 2 * ToInt( hasTop );
		int index = 0;
		while ( _cabac.Decode( 54 + context ) != 0 )
		{
			context = (context >> 2) + 4;
			if ( ++index >= 32 )
				throw new InvalidDataException( "Invalid reference picture" );
		}

		return index;
	}

	private int ReadCabacDifference( int context, int sum )
	{
		if ( _cabac.Decode( context + (sum < 3 ? 0 : sum > 32 ? 2 : 1) ) == 0 )
			return 0;

		int value = 1;
		context += 3;
		while ( value < 9 && _cabac.Decode( context ) != 0 )
		{
			if ( value < 4 )
				context++;
			value++;
		}

		if ( value == 9 )
			value += ReadGolomb( 3 );
		return _cabac.DecodeBypass() != 0 ? -value : value;
	}

	private int ReadGolomb( int bits )
	{
		int value = 0;
		while ( _cabac.DecodeBypass() != 0 )
		{
			value += 1 << bits;
			if ( ++bits > 24 )
				throw new InvalidDataException( "Invalid number in the slice" );
		}

		while ( bits-- > 0 )
			value += _cabac.DecodeBypass() << bits;
		return value;
	}

	private int ReadCabacBlock( BlockCategory category, int size, int plane, int x, int y )
	{
		int kind = (int)category;
		if ( category != BlockCategory.LargeLuma && _cabac.Decode( CodedContext + kind * 4 + GetCodedContext( category, plane, x, y ) ) == 0 )
			return 0;

		int significant = SignificantContexts[kind];
		int last = LastContexts[kind];
		int found = 0;
		int place = 0;
		byte[] places = _places;
		for ( ; place < size - 1; place++ )
		{
			int offset = category == BlockCategory.LargeLuma ? LargeSignificantOffsets[place] : category == BlockCategory.ChromaConstant ? Math.Min( place, 2 ) : place;
			if ( _cabac.Decode( significant + offset ) == 0 )
				continue;

			places[found++] = (byte)place;
			if ( category == BlockCategory.LargeLuma )
				offset = LargeLastOffsets[place];
			if ( _cabac.Decode( last + offset ) != 0 )
				break;
		}

		if ( place == size - 1 )
			places[found++] = (byte)place;

		ReadCabacLevels( LevelContexts[kind], found, category == BlockCategory.ChromaConstant ? 3 : 4 );
		return found;
	}

	private void ReadCabacLevels( int context, int count, int limit )
	{
		int ones = 0;
		int larger = 0;
		for ( int i = count - 1; i >= 0; i-- )
		{
			int level = 1;
			if ( _cabac.Decode( context + (larger > 0 ? 0 : Math.Min( 4, 1 + ones )) ) == 0 )
			{
				ones++;
			}
			else
			{
				int next = context + 5 + Math.Min( limit, larger );
				level = 2;
				while ( level < 15 && _cabac.Decode( next ) != 0 )
					level++;
				if ( level == 15 )
					level += ReadGolomb( 0 );
				larger++;
			}

			_levels[i] = _cabac.DecodeBypass() != 0 ? -level : level;
		}
	}

	private int GetCodedContext( BlockCategory category, int plane, int x, int y )
	{
		int left;
		int top;
		if ( category is BlockCategory.LumaConstant or BlockCategory.ChromaConstant )
		{
			left = _left < 0 ? -1 : _grid.ConstantFlags[_left] >> plane & 1;
			top = _top < 0 ? -1 : _grid.ConstantFlags[_top] >> plane & 1;
		}
		else
		{
			GetNeighbourCounts( plane, x, y, out left, out top );
		}

		bool isIntra = (_grid.Kinds[_macroblock] & MacroblockKind.Intra) != 0;
		return ToInt( left < 0 ? isIntra : left > 0 ) + 2 * ToInt( top < 0 ? isIntra : top > 0 );
	}
}
