namespace Emulotl.Switch;

public sealed class CeltBands
{
	private const int Bit = 8;
	private const int HalfTurn = 16384;
	private const float Diagonal = 0.70710678f;

	private static readonly ushort[] _powers = [16384, 17866, 19483, 21247, 23170, 25267, 27554, 30048];
	private static readonly byte[] _joinedMasks = [0, 1, 1, 1, 2, 3, 3, 3, 2, 3, 3, 3, 2, 3, 3, 3];
	private static readonly byte[] _splitMasks = [0x00, 0x03, 0x0C, 0x0F, 0x30, 0x33, 0x3C, 0x3F, 0xC0, 0xC3, 0xCC, 0xCF, 0xF0, 0xF3, 0xFC, 0xFF];
	private static readonly byte[] _blockOrder = [1, 0, 3, 0, 2, 1, 7, 0, 4, 3, 6, 1, 5, 2, 15, 0, 8, 7, 12, 3, 11, 4, 14, 1, 9, 6, 13, 2, 10, 5];

	private readonly float[] _history = new float[CeltTables.Edges[CeltFrame.Bands - 1] << 3];
	private readonly float[] _sideHistory = new float[CeltTables.Edges[CeltFrame.Bands - 1] << 3];
	private readonly float[] _folded = new float[CeltTables.Edges[CeltFrame.Bands - 1] << 3];
	private readonly float[] _swap = new float[CeltFrame.MaximumLength];

	private CeltFrame _frame;
	private OpusReader _reader;
	private int _band;
	private int _left;
	private int _intensity;
	private uint _seed;

	public bool IsInversionAllowed { get; init; }

	private struct Split
	{
		public bool IsInverted;
		public int Angle;
		public int Delta;
		public int Cost;
		public float Middle;
		public float Side;
	}

	public static uint NextRandom( uint seed ) => 1664525 * seed + 1013904223;

	public uint Read( CeltFrame frame, CeltAllocation allocation, Span<float> shapes, int total, uint seed )
	{
		_frame = frame;
		_reader = frame.Reader;
		_intensity = allocation.Intensity;
		_seed = seed;

		int balance = allocation.Balance;
		int blocks = frame.Blocks;
		int origin = frame.Edge( frame.First );
		int source = 0;
		bool isSourceFree = true;
		bool isDual = allocation.IsDual;
		Span<float> none = default;

		for ( _band = frame.First; _band < frame.Last; _band++ )
		{
			int start = frame.Edge( _band );
			int width = frame.Width( _band );
			bool isLast = _band == frame.Last - 1;
			Span<float> middle = shapes.Slice( start, width );
			Span<float> side = frame.Channels == 2 ? shapes.Slice( frame.Length + start, width ) : none;

			int position = _reader.FinePosition;
			if ( _band != frame.First )
				balance -= position;
			_left = total - position - 1;

			int bits = 0;
			if ( _band < allocation.Coded )
			{
				int share = balance / Math.Min( 3, allocation.Coded - _band );
				bits = Math.Clamp( Math.Min( _left + 1, allocation.Shapes[_band] + share ), 0, 16383 );
			}

			if ( (start - width >= origin || _band == frame.First + 1) && (isSourceFree || source == 0) )
				source = _band;
			if ( _band == frame.First + 1 )
				ExtendHistory( isDual );

			int fold = -1;
			(int middleMask, int sideMask) = ((1 << blocks) - 1, (1 << blocks) - 1);
			if ( source != 0 && (frame.Spread != CeltSpread.Aggressive || blocks > 1 || frame.Changes[_band] < 0) )
			{
				fold = Math.Max( 0, frame.Edge( source ) - origin - width );
				(middleMask, sideMask) = GetFoldMasks( source, fold + origin, width );
			}

			if ( isDual && _band == _intensity )
			{
				isDual = false;
				for ( int i = 0; i < start - origin; i++ )
					_history[i] = 0.5f * (_history[i] + _sideHistory[i]);
			}

			Span<float> folded = fold >= 0 ? _history.AsSpan( fold, width ) : none;
			Span<float> kept = isLast ? none : _history.AsSpan( start - origin, width );
			if ( isDual )
			{
				Span<float> sideFolded = fold >= 0 ? _sideHistory.AsSpan( fold, width ) : none;
				Span<float> sideKept = isLast ? none : _sideHistory.AsSpan( start - origin, width );
				middleMask = ReadBand( middle, bits / 2, blocks, folded, kept, 1, middleMask );
				sideMask = ReadBand( side, bits / 2, blocks, sideFolded, sideKept, 1, sideMask );
			}
			else
			{
				int mask = middleMask | sideMask;
				middleMask = side.IsEmpty
					? ReadBand( middle, bits, blocks, folded, kept, 1, mask )
					: ReadStereoBand( middle, side, bits, blocks, folded, kept, mask );
				sideMask = middleMask;
			}

			frame.Masks[_band * frame.Channels] = (byte)middleMask;
			frame.Masks[(_band + 1) * frame.Channels - 1] = (byte)sideMask;
			balance += allocation.Shapes[_band] + position;
			isSourceFree = bits > width * Bit;
		}

		return _seed;
	}

	private void ExtendHistory( bool isDual )
	{
		int first = _frame.Width( _frame.First );
		int second = _frame.Width( _frame.First + 1 );
		if ( second <= first )
			return;

		_history.AsSpan( 2 * first - second, second - first ).CopyTo( _history.AsSpan( first ) );
		if ( isDual )
			_sideHistory.AsSpan( 2 * first - second, second - first ).CopyTo( _sideHistory.AsSpan( first ) );
	}

	private (int Middle, int Side) GetFoldMasks( int source, int start, int width )
	{
		int first = source - 1;
		while ( _frame.Edge( first ) > start )
			first--;

		(int middle, int side) = (0, 0);
		int band = first;
		do
		{
			middle |= _frame.Masks[band * _frame.Channels];
			side |= _frame.Masks[(band + 1) * _frame.Channels - 1];
			band++;
		}
		while ( band < _band && (band < source || _frame.Edge( band ) < start + width) );
		return (middle, side);
	}

	private int ReadStereoBand( Span<float> middle, Span<float> side, int bits, int blocks, Span<float> folded, Span<float> kept, int fill )
	{
		int width = middle.Length;
		if ( width == 1 )
		{
			ReadSign( middle );
			ReadSign( side );
			Keep( middle, kept );
			return 1;
		}

		int fullFill = fill;
		Split split = ReadSplit( width, ref bits, blocks, blocks, _frame.Scale, true, ref fill );
		int mask = width == 2
			? ReadPair( middle, side, bits, blocks, folded, kept, fullFill, split )
			: ReadHalves( middle, side, bits, blocks, folded, kept, fill, split );

		if ( split.IsInverted )
		{
			foreach ( ref float value in side )
				value = -value;
		}

		return mask;
	}

	private int ReadPair( Span<float> middle, Span<float> side, int bits, int blocks, Span<float> folded, Span<float> kept, int fill, in Split split )
	{
		int signBits = split.Angle is not (0 or HalfTurn) ? Bit : 0;
		_left -= split.Cost + signBits;

		bool isSwapped = split.Angle > HalfTurn / 2;
		Span<float> first = isSwapped ? side : middle;
		Span<float> second = isSwapped ? middle : side;
		int sign = signBits > 0 && _reader.ReadBits( 1 ) != 0 ? -1 : 1;
		int mask = ReadBand( first, bits - signBits, blocks, folded, kept, 1, fill );
		second[0] = -sign * first[1];
		second[1] = sign * first[0];

		for ( int i = 0; i < 2; i++ )
		{
			float sum = split.Middle * middle[i];
			float difference = split.Side * side[i];
			middle[i] = sum - difference;
			side[i] = sum + difference;
		}

		return mask;
	}

	private int ReadHalves( Span<float> middle, Span<float> side, int bits, int blocks, Span<float> folded, Span<float> kept, int fill, in Split split )
	{
		(int middleBits, int sideBits) = Share( bits, split );
		int before = _left;
		int mask;
		if ( middleBits >= sideBits )
		{
			mask = ReadBand( middle, middleBits, blocks, folded, kept, 1, fill );
			sideBits += Unused( middleBits, before, split.Angle != 0 );
			mask |= ReadBand( side, sideBits, blocks, default, default, split.Side, fill >> blocks );
		}
		else
		{
			mask = ReadBand( side, sideBits, blocks, default, default, split.Side, fill >> blocks );
			middleBits += Unused( sideBits, before, split.Angle != HalfTurn );
			mask |= ReadBand( middle, middleBits, blocks, folded, kept, 1, fill );
		}

		Merge( middle, side, split.Middle );
		return mask;
	}

	private (int First, int Second) Share( int bits, in Split split )
	{
		_left -= split.Cost;
		int first = Math.Max( 0, Math.Min( bits, (bits - split.Delta) / 2 ) );
		return (first, bits - first);
	}

	private int Unused( int bits, int before, bool isShared )
	{
		int unused = bits - (before - _left);
		return isShared && unused > 3 * Bit ? unused - 3 * Bit : 0;
	}

	private static void Merge( Span<float> middle, Span<float> side, float scale )
	{
		float cross = 0;
		float energy = scale * scale;
		for ( int i = 0; i < middle.Length; i++ )
		{
			cross += side[i] * middle[i];
			energy += side[i] * side[i];
		}

		cross *= 2 * scale;
		if ( energy - cross < 6e-4f || energy + cross < 6e-4f )
		{
			middle.CopyTo( side );
			return;
		}

		float left = 1 / MathF.Sqrt( energy - cross );
		float right = 1 / MathF.Sqrt( energy + cross );
		for ( int i = 0; i < middle.Length; i++ )
		{
			float sum = scale * middle[i];
			float difference = side[i];
			middle[i] = left * (sum - difference);
			side[i] = right * (sum + difference);
		}
	}

	private void ReadSign( Span<float> shape )
	{
		shape[0] = 1;
		if ( _left < Bit )
			return;

		if ( _reader.ReadBits( 1 ) != 0 )
			shape[0] = -1;
		_left -= Bit;
	}

	private static void Keep( Span<float> shape, Span<float> kept )
	{
		if ( kept.IsEmpty )
			return;

		float scale = MathF.Sqrt( shape.Length );
		for ( int i = 0; i < shape.Length; i++ )
			kept[i] = scale * shape[i];
	}

	private int ReadBand( Span<float> shape, int bits, int blocks, Span<float> folded, Span<float> kept, float gain, int fill )
	{
		int width = shape.Length;
		if ( width == 1 )
		{
			ReadSign( shape );
			Keep( shape, kept );
			return 1;
		}

		bool isLong = blocks == 1;
		int size = width / blocks;
		int joins = Math.Max( _frame.Changes[_band], 0 );
		int splits = 0;
		while ( splits < -_frame.Changes[_band] && (size >> splits & 1) == 0 )
			splits++;

		if ( !folded.IsEmpty && (joins > 0 || splits > 0 || blocks > 1) )
		{
			folded.CopyTo( _folded );
			folded = _folded.AsSpan( 0, width );
		}

		for ( int i = 0; i < joins; i++ )
		{
			Combine( folded, width >> i, 1 << i );
			fill = _joinedMasks[fill & 0xF] | _joinedMasks[fill >> 4] << 2;
		}

		blocks >>= joins;
		size <<= joins;
		for ( int i = 0; i < splits; i++ )
		{
			Combine( folded, size, blocks );
			fill |= fill << blocks;
			blocks <<= 1;
			size >>= 1;
		}

		if ( blocks > 1 )
			Group( folded, size >> joins, blocks << joins, isLong );

		int mask = ReadPart( shape, bits, blocks, folded, _frame.Scale, gain, fill );

		if ( blocks > 1 )
			Ungroup( shape, size >> joins, blocks << joins, isLong );

		for ( int i = 0; i < splits; i++ )
		{
			blocks >>= 1;
			size <<= 1;
			mask |= mask >> blocks;
			Combine( shape, size, blocks );
		}

		for ( int i = 0; i < joins; i++ )
		{
			mask = _splitMasks[mask];
			Combine( shape, width >> i, 1 << i );
		}

		Keep( shape, kept );
		return mask & (1 << (blocks << joins)) - 1;
	}

	private int ReadPart( Span<float> shape, int bits, int blocks, Span<float> folded, int scale, float gain, int fill )
	{
		ReadOnlySpan<byte> costs = CeltTables.CacheCosts.AsSpan( CeltTables.CacheOffsets[(scale + 1) * CeltFrame.Bands + _band] );
		if ( scale < 0 || bits <= costs[costs[0]] + 12 || shape.Length <= 2 )
			return ReadPulses( shape, bits, blocks, folded, costs, gain, fill );

		int half = shape.Length / 2;
		int before = blocks;
		scale--;
		if ( blocks == 1 )
			fill = fill & 1 | fill << 1;
		blocks = blocks + 1 >> 1;

		Split split = ReadSplit( half, ref bits, blocks, before, scale, false, ref fill );
		if ( before > 1 && (split.Angle & HalfTurn - 1) != 0 )
		{
			if ( split.Angle > HalfTurn / 2 )
				split.Delta -= split.Delta >> 4 - scale;
			else
				split.Delta = Math.Min( 0, split.Delta + (half * Bit >> 5 - scale) );
		}

		(int firstBits, int secondBits) = Share( bits, split );
		Span<float> firstFolded = folded.IsEmpty ? default : folded[..half];
		Span<float> secondFolded = folded.IsEmpty ? default : folded.Slice( half, half );
		int left = _left;
		int first;
		int second;
		if ( firstBits >= secondBits )
		{
			first = ReadPart( shape[..half], firstBits, blocks, firstFolded, scale, gain * split.Middle, fill );
			secondBits += Unused( firstBits, left, split.Angle != 0 );
			second = ReadPart( shape[half..], secondBits, blocks, secondFolded, scale, gain * split.Side, fill >> blocks );
		}
		else
		{
			second = ReadPart( shape[half..], secondBits, blocks, secondFolded, scale, gain * split.Side, fill >> blocks );
			firstBits += Unused( secondBits, left, split.Angle != HalfTurn );
			first = ReadPart( shape[..half], firstBits, blocks, firstFolded, scale, gain * split.Middle, fill );
		}

		return first | second << (before >> 1);
	}

	private int ReadPulses( Span<float> shape, int bits, int blocks, Span<float> folded, ReadOnlySpan<byte> costs, float gain, int fill )
	{
		int index = ChoosePulses( costs, bits );
		while ( index > 0 && _left < costs[index] + 1 )
			index--;

		if ( index == 0 )
			return Fold( shape, blocks, folded, gain, fill );

		_left -= costs[index] + 1;
		int pulses = index < 8 ? index : 8 + (index & 7) << (index >> 3) - 1;
		return CeltPulses.Read( _reader, shape, pulses, _frame.Spread, blocks, gain );
	}

	private static int ChoosePulses( ReadOnlySpan<byte> costs, int bits )
	{
		int low = 0;
		int high = costs[0];
		bits--;
		for ( int i = 0; i < 6; i++ )
		{
			int middle = low + high + 1 >> 1;
			if ( costs[middle] >= bits )
				high = middle;
			else
				low = middle;
		}

		int lowCost = low == 0 ? -1 : costs[low];
		return bits - lowCost <= costs[high] - bits ? low : high;
	}

	private int Fold( Span<float> shape, int blocks, Span<float> folded, float gain, int fill )
	{
		int full = (1 << blocks) - 1;
		fill &= full;
		if ( fill == 0 )
		{
			shape.Clear();
			return 0;
		}

		for ( int i = 0; i < shape.Length; i++ )
		{
			_seed = NextRandom( _seed );
			if ( folded.IsEmpty )
				shape[i] = (int)_seed >> 20;
			else
				shape[i] = folded[i] + ((_seed & 0x8000) != 0 ? 1f / 256 : -1f / 256);
		}

		CeltPulses.Normalize( shape, gain );
		return folded.IsEmpty ? full : fill;
	}

	private Split ReadSplit( int width, ref int bits, int blocks, int before, int scale, bool isStereo, ref int fill )
	{
		int limit = CeltTables.WidthLogs[_band] + scale * Bit;
		int steps = isStereo && _band >= _intensity ? 1 : CountSteps( width, bits, limit, isStereo );
		int position = _reader.FinePosition;

		Split split = default;
		if ( steps > 1 )
			split.Angle = ReadAngle( width, steps, before, isStereo ) * HalfTurn / steps;
		else if ( isStereo && bits > 2 * Bit && _left > 2 * Bit )
			split.IsInverted = _reader.ReadFlag( 2 ) && IsInversionAllowed;

		split.Cost = _reader.FinePosition - position;
		bits -= split.Cost;

		int mask = (1 << blocks) - 1;
		switch ( split.Angle )
		{
			case 0:
				split.Middle = 32767f / 32768;
				split.Delta = -HalfTurn;
				fill &= mask;
				break;
			case HalfTurn:
				split.Side = 32767f / 32768;
				split.Delta = HalfTurn;
				fill &= mask << blocks;
				break;
			default:
				int middle = Cosine( split.Angle );
				int side = Cosine( HalfTurn - split.Angle );
				split.Middle = middle / 32768f;
				split.Side = side / 32768f;
				split.Delta = MultiplyRound( width - 1 << 7, LogTangent( side, middle ) );
				break;
		}

		return split;
	}

	private static int CountSteps( int width, int bits, int limit, bool isStereo )
	{
		bool isPair = isStereo && width == 2;
		int offset = (limit >> 1) - (isPair ? 16 : 4);
		int parts = 2 * width - (isPair ? 2 : 1);
		int share = Math.Min( (bits + parts * offset) / parts, Math.Min( bits - limit - 4 * Bit, 8 * Bit ) );
		return share < Bit / 2 ? 1 : (_powers[share & 7] >> 14 - (share >> 3)) + 1 >> 1 << 1;
	}

	private int ReadAngle( int width, int steps, int blocks, bool isStereo )
	{
		int half = steps / 2;
		if ( isStereo && width > 2 )
			return ReadSteppedAngle( half );
		return blocks > 1 || isStereo ? _reader.ReadUniform( steps + 1 ) : ReadTriangularAngle( steps, half );
	}

	private int ReadSteppedAngle( int half )
	{
		int common = 3 * (half + 1);
		int total = common + half;
		int target = _reader.Peek( total );
		if ( target < common )
		{
			int near = target / 3;
			_reader.Accept( 3 * near, 3 * near + 3, total );
			return near;
		}

		_reader.Accept( target, target + 1, total );
		return half + 1 + target - common;
	}

	private int ReadTriangularAngle( int steps, int half )
	{
		int total = (half + 1) * (half + 1);
		int target = _reader.Peek( total );
		int angle;
		int size;
		int low;
		if ( target < half * (half + 1) >> 1 )
		{
			angle = SquareRoot( 8 * target + 1 ) - 1 >> 1;
			size = angle + 1;
			low = angle * (angle + 1) >> 1;
		}
		else
		{
			angle = 2 * (steps + 1) - SquareRoot( 8 * (total - target - 1) + 1 ) >> 1;
			size = steps + 1 - angle;
			low = total - ((steps + 1 - angle) * (steps + 2 - angle) >> 1);
		}

		_reader.Accept( low, low + size, total );
		return angle;
	}

	private static int SquareRoot( int value ) => (int)Math.Sqrt( value );

	private static int MultiplyRound( int left, int right ) => 16384 + (short)left * (short)right >> 15;

	private static int Cosine( int angle )
	{
		int square = 4096 + angle * angle >> 13;
		return 32768 - square + MultiplyRound( square, -7651 + MultiplyRound( square, 8277 + MultiplyRound( -626, square ) ) );
	}

	private static int LogTangent( int sine, int cosine )
	{
		int sineLength = OpusReader.BitLength( (uint)sine );
		int cosineLength = OpusReader.BitLength( (uint)cosine );
		return (sineLength - cosineLength << 11) + LogPart( sine << 15 - sineLength ) - LogPart( cosine << 15 - cosineLength );
	}

	private static int LogPart( int value ) => MultiplyRound( value, MultiplyRound( value, -2597 ) + 7932 );

	private static void Combine( Span<float> shape, int size, int stride )
	{
		if ( shape.IsEmpty )
			return;

		for ( int i = 0; i < stride; i++ )
		{
			for ( int j = i; j < size * stride; j += 2 * stride )
			{
				float first = Diagonal * shape[j];
				float second = Diagonal * shape[j + stride];
				shape[j] = first + second;
				shape[j + stride] = first - second;
			}
		}
	}

	private void Group( Span<float> shape, int size, int stride, bool isOrdered )
	{
		if ( shape.IsEmpty )
			return;

		for ( int i = 0; i < stride; i++ )
		{
			int target = (isOrdered ? _blockOrder[stride - 2 + i] : i) * size;
			for ( int j = 0; j < size; j++ )
				_swap[target + j] = shape[j * stride + i];
		}

		_swap.AsSpan( 0, size * stride ).CopyTo( shape );
	}

	private void Ungroup( Span<float> shape, int size, int stride, bool isOrdered )
	{
		for ( int i = 0; i < stride; i++ )
		{
			int source = (isOrdered ? _blockOrder[stride - 2 + i] : i) * size;
			for ( int j = 0; j < size; j++ )
				_swap[j * stride + i] = shape[source + j];
		}

		_swap.AsSpan( 0, size * stride ).CopyTo( shape );
	}
}
