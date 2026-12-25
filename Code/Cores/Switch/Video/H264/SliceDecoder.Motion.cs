using System.IO;

namespace Emulotl.Switch;

public sealed partial class SliceDecoder
{
	private enum PartShape
	{
		Whole,
		Wide,
		Tall,
		Quarter,
	}

	private const int Missing = -2;
	private const int Unused = -1;
	private const int FirstList = 1;
	private const int EvenWeight = 32;
	private const int BidirectionalQuarters = 22;

	private static readonly byte[] FirstPartLists = [1, 2, 1, 2, 1, 2, 3, 3, 3];
	private static readonly byte[] SecondPartLists = [1, 2, 2, 1, 3, 3, 1, 2, 3];
	private static readonly byte[] QuarterLists = [0, 1, 2, 3, 1, 1, 2, 2, 3, 3, 1, 2, 3];
	private static readonly PartShape[] QuarterShapes =
	[
		PartShape.Quarter, PartShape.Whole, PartShape.Whole, PartShape.Whole,
		PartShape.Wide, PartShape.Tall, PartShape.Wide, PartShape.Tall, PartShape.Wide, PartShape.Tall,
		PartShape.Quarter, PartShape.Quarter, PartShape.Quarter,
	];

	private readonly int[] _directScales = new int[32];
	private readonly int[,] _impliedWeights = new int[32, 32];
	private readonly int[] _quarterTypes = new int[4];
	private readonly int[] _quarterLists = new int[4];
	private readonly PartShape[] _quarterShapes = new PartShape[4];
	private bool _isFirstShortTerm;

	private static int Pack( int x, int y ) => y << 16 | x & 0xFFFF;

	private void PrepareBidirectional()
	{
		List<PictureReference> first = _header.Lists[0];
		List<PictureReference> second = _header.Lists[1];
		int order = _parameters.Order;
		_isFirstShortTerm = !second[0].IsLongTerm;
		for ( int i = 0; i < first.Count; i++ )
		{
			_directScales[i] = GetScale( first[i], second[0], order );
			for ( int j = 0; j < second.Count; j++ )
			{
				int scale = first[i].IsLongTerm || second[j].IsLongTerm || first[i].Order == second[j].Order ? 128 : GetScale( first[i], second[j], order );
				scale >>= 2;
				_impliedWeights[i, j] = scale is < -64 or > 128 ? EvenWeight : scale;
			}
		}
	}

	private static int GetScale( PictureReference first, PictureReference second, int order )
	{
		int distance = Math.Clamp( second.Order - first.Order, -128, 127 );
		if ( distance == 0 || first.IsLongTerm )
			return 256;

		int current = Math.Clamp( order - first.Order, -128, 127 );
		int inverse = (16384 + Math.Abs( distance / 2 )) / distance;
		return Math.Clamp( current * inverse + 32 >> 6, -1024, 1023 );
	}

	private void DecodeInter( int type )
	{
		bool canUseLarge = true;
		if ( !IsForward && type == 0 )
		{
			_grid.Kinds[_macroblock] = MacroblockKind.Direct;
			DeriveDirect( FullLumaPattern );
			canUseLarge = _parameters.InfersLargeDirect;
		}
		else if ( IsForward ? type >= 3 : type == BidirectionalQuarters )
		{
			canUseLarge = ReadQuarters( IsForward && type == 4 );
		}
		else
		{
			ReadParts( type );
		}

		int pattern = ReadPattern( false );
		bool isLarge = (pattern & FullLumaPattern) != 0 && _parameters.AllowsLargeTransform && canUseLarge && ReadTransformFlag();
		if ( isLarge )
			_grid.Kinds[_macroblock] |= MacroblockKind.LargeTransform;
		ReadResidual( pattern, false, false, isLarge );

		CompensateMotion();
		AddLuma( isLarge );
		if ( _parameters.HasChroma )
			AddChroma( pattern );
	}

	private void ReadParts( int type )
	{
		PartShape shape;
		int firstLists = FirstList;
		int secondLists = FirstList;
		if ( IsForward )
		{
			shape = (PartShape)type;
		}
		else if ( type < 4 )
		{
			shape = PartShape.Whole;
			firstLists = type;
		}
		else
		{
			shape = (type & 1) == 0 ? PartShape.Wide : PartShape.Tall;
			firstLists = FirstPartLists[(type - 4) / 2];
			secondLists = SecondPartLists[(type - 4) / 2];
		}

		int parts = shape == PartShape.Whole ? 1 : 2;
		int width = shape == PartShape.Tall ? 2 : 4;
		int height = shape == PartShape.Wide ? 2 : 4;
		for ( int list = 0; list < 2; list++ )
		{
			for ( int part = 0; part < parts; part++ )
			{
				if ( ((part == 0 ? firstLists : secondLists) >> list & 1) == 0 )
					continue;

				int x = shape == PartShape.Tall ? part * 2 : 0;
				int y = shape == PartShape.Wide ? part * 2 : 0;
				int index = ReadReference( list, y + x / 2, _header.Lists[list].Count );
				SetReference( list, x / 2, y / 2, width / 2, height / 2, index, index > 0 );
			}
		}

		for ( int list = 0; list < 2; list++ )
		{
			for ( int part = 0; part < parts; part++ )
			{
				if ( ((part == 0 ? firstLists : secondLists) >> list & 1) == 0 )
					continue;

				int x = shape == PartShape.Tall ? part * 2 : 0;
				int y = shape == PartShape.Wide ? part * 2 : 0;
				ReadVector( list, x, y, width, height, shape );
			}
		}
	}

	private bool ReadQuarters( bool isFirstOnly )
	{
		bool canUseLarge = true;
		int direct = 0;
		for ( int part = 0; part < 4; part++ )
		{
			int type = ReadPartType();
			if ( type > (IsForward ? 3 : 12) )
				throw new InvalidDataException( "Invalid macroblock type" );

			_quarterTypes[part] = type;
			_quarterLists[part] = IsForward ? FirstList : QuarterLists[type];
			_quarterShapes[part] = IsForward ? (PartShape)type : QuarterShapes[type];
			if ( _quarterLists[part] == 0 )
			{
				direct |= 1 << part;
				canUseLarge &= _parameters.InfersLargeDirect;
			}
			else
			{
				canUseLarge &= _quarterShapes[part] == PartShape.Whole;
			}
		}

		if ( direct != 0 )
			DeriveDirect( direct );

		for ( int list = 0; list < 2; list++ )
		{
			for ( int part = 0; part < 4; part++ )
			{
				if ( (_quarterLists[part] >> list & 1) == 0 )
					continue;

				int index = isFirstOnly ? 0 : ReadReference( list, part, _header.Lists[list].Count );
				SetReference( list, part & 1, part >> 1, 1, 1, index, index > 0 );
			}
		}

		for ( int list = 0; list < 2; list++ )
		{
			for ( int part = 0; part < 4; part++ )
			{
				if ( (_quarterLists[part] >> list & 1) == 0 )
					continue;

				PartShape shape = _quarterShapes[part];
				int width = shape is PartShape.Tall or PartShape.Quarter ? 1 : 2;
				int height = shape is PartShape.Wide or PartShape.Quarter ? 1 : 2;
				for ( int y = 0; y < 2; y += height )
				{
					for ( int x = 0; x < 2; x += width )
						ReadVector( list, (part & 1) * 2 + x, (part & 2) + y, width, height, PartShape.Quarter );
				}
			}
		}

		return canUseLarge;
	}

	private void SetReference( int list, int x, int y, int width, int height, int index, bool isLater )
	{
		int stride = _grid.Width * 2;
		int source = index < 0 ? 0 : GetSerial( list, index );
		for ( int row = 0; row < height; row++ )
		{
			int start = (_line * 2 + y + row) * stride + _column * 2 + x;
			for ( int i = start; i < start + width; i++ )
			{
				_target.Indices[list][i] = (sbyte)index;
				_target.Sources[list][i] = source;
				_grid.HasLaterReference[list][i] = isLater;
			}
		}
	}

	private int GetSerial( int list, int index )
	{
		List<PictureReference> references = _header.Lists[list];
		if ( index >= references.Count || references[index].Picture is not { } picture )
			throw new InvalidDataException( "The reference picture is missing" );
		return picture.Serial;
	}

	private void SetVector( int list, int x, int y, int width, int height, int vector )
	{
		int stride = _grid.Width * 4;
		for ( int row = 0; row < height; row++ )
			Array.Fill( _target.Vectors[list], vector, (_line * 4 + y + row) * stride + _column * 4 + x, width );
	}

	private int GetReference( int list, int x, int y, out int vector )
	{
		vector = 0;
		int macroblock = y < 0 ? x < 0 ? _topLeft : x > 3 ? _topRight : _top : x < 0 ? _left : x > 3 ? -1 : _macroblock;
		if ( macroblock < 0 )
			return Missing;

		int column = _column * 4 + x;
		int line = _line * 4 + y;
		vector = _target.Vectors[list][line * _grid.Width * 4 + column];
		return _target.Indices[list][(line >> 1) * _grid.Width * 2 + (column >> 1)];
	}

	private int GetCorner( int list, int x, int y, int width, out int vector )
	{
		int right = x + width;
		bool isDecoded = y == 0 || right < 4 && BlockOrder[(y - 1) * 4 + right] < BlockOrder[y * 4 + x];
		if ( isDecoded )
		{
			int index = GetReference( list, right, y - 1, out vector );
			if ( index != Missing )
				return index;
		}

		return GetReference( list, x - 1, y - 1, out vector );
	}

	private int PredictVector( int list, int x, int y, int width, int index, PartShape shape )
	{
		int left = GetReference( list, x - 1, y, out int leftVector );
		if ( left == index && (shape == PartShape.Wide && y > 0 || shape == PartShape.Tall && x == 0) )
			return leftVector;

		int top = GetReference( list, x, y - 1, out int topVector );
		if ( shape == PartShape.Wide && y == 0 && top == index )
			return topVector;

		int corner = GetCorner( list, x, y, width, out int cornerVector );
		if ( shape == PartShape.Tall && x > 0 && corner == index )
			return cornerVector;

		if ( top == Missing && corner == Missing && left != Missing )
			return leftVector;

		int matches = ToInt( left == index ) + ToInt( top == index ) + ToInt( corner == index );
		if ( matches == 1 )
			return left == index ? leftVector : top == index ? topVector : cornerVector;
		return Pack( GetMedian( (short)leftVector, (short)topVector, (short)cornerVector ), GetMedian( leftVector >> 16, topVector >> 16, cornerVector >> 16 ) );
	}

	private static int GetMedian( int a, int b, int c ) => Math.Max( Math.Min( a, b ), Math.Min( Math.Max( a, b ), c ) );

	private void ReadVector( int list, int x, int y, int width, int height, PartShape shape )
	{
		int index = _target.Indices[list][(_line * 2 + (y >> 1)) * _grid.Width * 2 + _column * 2 + (x >> 1)];
		int predicted = PredictVector( list, x, y, width, index, shape );
		int differenceX;
		int differenceY;
		if ( _parameters.IsCabac )
		{
			int stride = _grid.Width * 4;
			int position = (_line * 4 + y) * stride + _column * 4 + x;
			ushort[] differences = _grid.Differences[list];
			int left = x > 0 || _left >= 0 ? differences[position - 1] : 0;
			int top = y > 0 || _top >= 0 ? differences[position - stride] : 0;
			differenceX = ReadCabacDifference( 40, (left & 0xFF) + (top & 0xFF) );
			differenceY = ReadCabacDifference( 47, (left >> 8) + (top >> 8) );
			ushort stored = (ushort)(Math.Min( Math.Abs( differenceX ), 0xFF ) | Math.Min( Math.Abs( differenceY ), 0xFF ) << 8);
			for ( int row = 0; row < height; row++ )
				Array.Fill( differences, stored, position + row * stride, width );
		}
		else
		{
			differenceX = _reader.ReadSigned();
			differenceY = _reader.ReadSigned();
		}

		SetVector( list, x, y, width, height, Pack( (short)predicted + differenceX, (predicted >> 16) + differenceY ) );
	}

	private void PredictSkipped()
	{
		SetReference( 0, 0, 0, 2, 2, 0, false );
		int left = GetReference( 0, -1, 0, out int leftVector );
		int top = GetReference( 0, 0, -1, out int topVector );
		bool isStill = left == Missing || top == Missing || left == 0 && leftVector == 0 || top == 0 && topVector == 0;
		SetVector( 0, 0, 0, 4, 4, isStill ? 0 : PredictVector( 0, 0, 0, 4, 0, PartShape.Whole ) );
	}

	private void DeriveDirect( int parts )
	{
		if ( _header.Lists[1][0].Picture is not { } colocated )
			throw new InvalidDataException( "The reference picture is missing" );

		if ( _header.IsDirectSpatial )
			DeriveSpatial( parts, colocated );
		else
			DeriveTemporal( parts, colocated );
	}

	private void DeriveSpatial( int parts, VideoPicture colocated )
	{
		int first = FindSpatialReference( 0 );
		int second = FindSpatialReference( 1 );
		bool isZero = first < 0 && second < 0;
		if ( isZero )
			first = second = 0;
		int firstVector = isZero || first < 0 ? 0 : PredictVector( 0, 0, 0, 4, first, PartShape.Whole );
		int secondVector = isZero || second < 0 ? 0 : PredictVector( 1, 0, 0, 4, second, PartShape.Whole );

		for ( int part = 0; part < 4; part++ )
		{
			if ( (parts >> part & 1) == 0 )
				continue;

			int x = (part & 1) * 2;
			int y = part & 2;
			SetReference( 0, x / 2, y / 2, 1, 1, first, false );
			SetReference( 1, x / 2, y / 2, 1, 1, second, false );
			SetVector( 0, x, y, 2, 2, firstVector );
			SetVector( 1, x, y, 2, 2, secondVector );
			if ( isZero || !_isFirstShortTerm || first != 0 && second != 0 )
				continue;

			int size = _parameters.InfersLargeDirect ? 2 : 1;
			for ( int block = 0; block < 4; block += size * size )
			{
				int blockX = x + (block & 1);
				int blockY = y + (block >> 1);
				if ( !IsColocatedStill( colocated, blockX, blockY ) )
					continue;
				if ( first == 0 )
					SetVector( 0, blockX, blockY, size, size, 0 );
				if ( second == 0 )
					SetVector( 1, blockX, blockY, size, size, 0 );
			}
		}
	}

	private int FindSpatialReference( int list )
	{
		int left = GetReference( list, -1, 0, out _ );
		int top = GetReference( list, 0, -1, out _ );
		int corner = GetCorner( list, 0, 0, 4, out _ );
		return Math.Max( (int)Math.Min( (uint)left, Math.Min( (uint)top, (uint)corner ) ), Unused );
	}

	private int FindColocated( VideoPicture colocated, int x, int y, out int vector, out int source )
	{
		if ( _parameters.InfersLargeDirect )
		{
			x = x >> 1 != 0 ? 3 : 0;
			y = y >> 1 != 0 ? 3 : 0;
		}

		int column = _column * 4 + x;
		int line = _line * 4 + y;
		int part = (line >> 1) * _grid.Width * 2 + (column >> 1);
		int list = colocated.Indices[0][part] >= 0 ? 0 : 1;
		vector = colocated.Vectors[list][line * _grid.Width * 4 + column];
		source = colocated.Sources[list][part];
		return colocated.Indices[list][part];
	}

	private bool IsColocatedStill( VideoPicture colocated, int x, int y )
		=> FindColocated( colocated, x, y, out int vector, out _ ) == 0 && (short)vector is >= -1 and <= 1 && vector >> 16 is >= -1 and <= 1;

	private void DeriveTemporal( int parts, VideoPicture colocated )
	{
		int size = _parameters.InfersLargeDirect ? 2 : 1;
		for ( int part = 0; part < 4; part++ )
		{
			if ( (parts >> part & 1) == 0 )
				continue;

			int x = (part & 1) * 2;
			int y = part & 2;
			int found = FindColocated( colocated, x, y, out _, out int source );
			int first = found < 0 ? 0 : FindFirstReference( source );
			SetReference( 0, x / 2, y / 2, 1, 1, first, false );
			SetReference( 1, x / 2, y / 2, 1, 1, 0, false );
			for ( int block = 0; block < 4; block += size * size )
			{
				int blockX = x + (block & 1);
				int blockY = y + (block >> 1);
				FindColocated( colocated, blockX, blockY, out int vector, out _ );
				int vectorX = found < 0 ? 0 : (short)vector;
				int vectorY = found < 0 ? 0 : vector >> 16;
				int scale = _directScales[first];
				int firstX = scale * vectorX + 128 >> 8;
				int firstY = scale * vectorY + 128 >> 8;
				SetVector( 0, blockX, blockY, size, size, Pack( firstX, firstY ) );
				SetVector( 1, blockX, blockY, size, size, Pack( firstX - vectorX, firstY - vectorY ) );
			}
		}
	}

	private int FindFirstReference( int source )
	{
		List<PictureReference> references = _header.Lists[0];
		for ( int i = 0; i < references.Count; i++ )
		{
			if ( references[i].Picture?.Serial == source )
				return i;
		}

		return 0;
	}

	private void CompensateMotion()
	{
		if ( IsUniform( 0, 0, 4 ) && HasOneReference() )
		{
			CompensatePart( 0, 0, 4 );
			return;
		}

		for ( int part = 0; part < 4; part++ )
		{
			int x = (part & 1) * 2;
			int y = part & 2;
			if ( IsUniform( x, y, 2 ) )
			{
				CompensatePart( x, y, 2 );
				continue;
			}

			for ( int block = 0; block < 4; block++ )
				CompensatePart( x + (block & 1), y + (block >> 1), 1 );
		}
	}

	private bool HasOneReference()
	{
		int stride = _grid.Width * 2;
		int position = _line * 2 * stride + _column * 2;
		foreach ( sbyte[] indices in _target.Indices )
		{
			int index = indices[position];
			if ( indices[position + 1] != index || indices[position + stride] != index || indices[position + stride + 1] != index )
				return false;
		}

		return true;
	}

	private bool IsUniform( int x, int y, int size )
	{
		int stride = _grid.Width * 4;
		int position = (_line * 4 + y) * stride + _column * 4 + x;
		foreach ( int[] vectors in _target.Vectors )
		{
			int vector = vectors[position];
			for ( int row = 0; row < size; row++ )
			{
				if ( vectors.AsSpan( position + row * stride, size ).ContainsAnyExcept( vector ) )
					return false;
			}
		}

		return true;
	}

	private void CompensatePart( int x, int y, int size )
	{
		int column = _column * 4 + x;
		int line = _line * 4 + y;
		int part = (line >> 1) * _grid.Width * 2 + (column >> 1);
		int block = line * _grid.Width * 4 + column;
		int first = _target.Indices[0][part];
		int second = _target.Indices[1][part];
		int firstVector = _target.Vectors[0][block];
		int secondVector = _target.Vectors[1][block];
		for ( int plane = 0; plane < (_parameters.HasChroma ? 3 : 1); plane++ )
		{
			int scale = plane == 0 ? 4 : 2;
			int stride = plane == 0 ? _target.Width : _target.Width / 2;
			int pixelX = column * scale;
			int pixelY = line * scale;
			int offset = pixelY * stride + pixelX;
			byte[] target = _target.Planes[plane];
			if ( first >= 0 && second >= 0 )
			{
				_inter.PredictBoth( _header.Lists[0][first].Picture, _header.Lists[1][second].Picture, plane,
					pixelX, pixelY, size * scale, size * scale, firstVector, secondVector, target, offset, stride );
				CombineBoth( plane, first, second, size * scale, target, offset, stride );
				continue;
			}

			int list = first >= 0 ? 0 : 1;
			int index = list == 0 ? first : second;
			_inter.PredictPlane( _header.Lists[list][index].Picture, plane, pixelX, pixelY, size * scale, size * scale, list == 0 ? firstVector : secondVector, target, offset, stride );
			if ( _header.HasWeights )
				ScaleOne( plane, list, index, size * scale, target, offset, stride );
		}
	}

	private void ScaleOne( int plane, int list, int index, int size, byte[] target, int offset, int stride )
	{
		int bits = plane == 0 ? _header.LumaWeightBits : _header.ChromaWeightBits;
		PredictionWeight weight = _header.Weights[list, index, plane];
		if ( weight.Offset != 0 || weight.Scale != 1 << bits )
			InterPredictor.Scale( size, size, weight, bits, target, offset, stride );
	}

	private void CombineBoth( int plane, int first, int second, int size, byte[] target, int offset, int stride )
	{
		int bits = plane == 0 ? _header.LumaWeightBits : _header.ChromaWeightBits;
		PredictionWeight firstWeight;
		PredictionWeight secondWeight;
		if ( _header.HasWeights )
		{
			firstWeight = _header.Weights[0, first, plane];
			secondWeight = _header.Weights[1, second, plane];
		}
		else if ( _parameters.BiWeighting == 2 )
		{
			bits = 5;
			int weight = _impliedWeights[first, second];
			firstWeight = new PredictionWeight( 64 - weight, 0 );
			secondWeight = new PredictionWeight( weight, 0 );
		}
		else
		{
			_inter.AverageSecond( size, size, target, offset, stride );
			return;
		}

		if ( firstWeight.Scale == secondWeight.Scale && firstWeight.Scale == 1 << bits && firstWeight.Offset + secondWeight.Offset == 0 )
			_inter.AverageSecond( size, size, target, offset, stride );
		else
			_inter.BlendSecond( size, size, firstWeight, secondWeight, bits, target, offset, stride );
	}
}
