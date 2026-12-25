namespace Emulotl.Switch;

public sealed partial class Vp9Tile
{
	private const int LargestTransformArea = 32 * 32;
	private const int EndToken = 3;

	private readonly ushort[] _leftCoefficients = new ushort[Vp9Picture.PlaneCount];
	private readonly int[] _coefficients = new int[LargestTransformArea];
	private readonly byte[] _magnitudes = new byte[LargestTransformArea];
	private int _usedPositions;

	private void ClearCoefficientContexts()
	{
		for ( int plane = 0; plane < Vp9Picture.PlaneCount; plane++ )
		{
			int unit = plane == 0 ? 2 : 1;
			ref ushort above = ref _frame.AboveCoefficients[(_column >> 3) * Vp9Picture.PlaneCount + plane];
			ref ushort left = ref _leftCoefficients[plane];
			above &= (ushort)~((1 << _width * unit) - 1 << (_column & 7) * unit);
			left &= (ushort)~((1 << _height * unit) - 1 << (_row & 7) * unit);
		}
	}

	private int ReadCoefficients( in Vp9Block block, int plane, int transform, int kind, int x, int y )
	{
		int unit = plane == 0 ? 2 : 1;
		int perSuper = unit * SuperSize;
		int columnShift = x & perSuper - 1;
		int rowShift = y & perSuper - 1;
		int span = (1 << (1 << transform)) - 1;
		ref ushort above = ref _frame.AboveCoefficients[(_column >> 3) * Vp9Picture.PlaneCount + plane];
		ref ushort left = ref _leftCoefficients[plane];
		int context = ((above >> columnShift & span) != 0 ? 1 : 0) + ((left >> rowShift & span) != 0 ? 1 : 0);

		int count = ReadTokens( block, plane != 0, transform, Vp9Tables.Scans[transform][kind], context );
		above = (ushort)(above & ~(span << columnShift));
		left = (ushort)(left & ~(span << rowShift));
		if ( count > 0 )
		{
			above |= (ushort)(GetVisible( span, _frame.Columns * unit - x ) << columnShift);
			left |= (ushort)(GetVisible( span, _frame.Rows * unit - y ) << rowShift);
		}

		return count;
	}

	private static int GetVisible( int span, int count ) => count >= 8 ? span : span & (1 << count) - 1;

	private int ReadTokens( in Vp9Block block, bool isChroma, int transform, Vp9Scan scan, int context )
	{
		const int ContextStride = 4;
		const int BandStride = ContextStride * 6;
		const int KindStride = BandStride * 6;

		byte[] probabilities = _probabilities;
		uint[] counts = _counts;
		byte[] magnitudes = _magnitudes;
		short[] positions = scan.Positions;
		short[] neighbours = scan.Neighbours;
		Vp9Reader reader = _reader;
		int kind = ((transform * 2 + (isChroma ? 1 : 0)) * 2 + (block.IsInter ? 1 : 0)) * KindStride;
		ReadOnlySpan<byte> bands = transform == 0 ? Vp9Tables.SmallBands : Vp9Tables.LargeBands;
		int quantizer = _frame.GetQuantizer( block.Segment, isChroma, true );
		int laterQuantizer = _frame.GetQuantizer( block.Segment, isChroma, false );
		int shift = transform == LargestTransform ? 1 : 0;
		int end = 16 << transform * 2;
		int used = 0;
		bool canEnd = true;
		int index = 0;
		while ( index < end )
		{
			int band = index < bands.Length ? bands[index] : 5;
			int offset = kind + band * BandStride + context * ContextStride;
			if ( canEnd )
			{
				counts[Vp9Layout.Count.Branch + (offset >> 2)]++;
				if ( reader.Read( probabilities[Vp9Layout.Probability.Coefficient + offset] ) == 0 )
				{
					counts[Vp9Layout.Count.Coefficient + offset + EndToken]++;
					break;
				}
			}

			int position = positions[index++];
			if ( reader.Read( probabilities[Vp9Layout.Probability.Coefficient + offset + 1] ) == 0 )
			{
				counts[Vp9Layout.Count.Coefficient + offset]++;
				magnitudes[position] = 0;
				canEnd = false;
			}
			else
			{
				int value;
				if ( reader.Read( probabilities[Vp9Layout.Probability.Coefficient + offset + 2] ) == 0 )
				{
					counts[Vp9Layout.Count.Coefficient + offset + 1]++;
					magnitudes[position] = 1;
					value = 1;
				}
				else
				{
					counts[Vp9Layout.Count.Coefficient + offset + 2]++;
					value = ReadLargeToken( probabilities[Vp9Layout.Probability.Coefficient + offset + 2], out magnitudes[position] );
				}

				value = value * quantizer >> shift;
				_coefficients[position] = (short)(reader.ReadSign() != 0 ? -value : value);
				used |= position;
				canEnd = true;
			}

			quantizer = laterQuantizer;
			if ( index < end )
				context = 1 + magnitudes[neighbours[index * 2]] + magnitudes[neighbours[index * 2 + 1]] >> 1;
		}

		_usedPositions = used;
		return index;
	}

	private int ReadLargeToken( int probability, out byte magnitude )
	{
		Vp9Reader reader = _reader;
		ReadOnlySpan<byte> tail = Vp9Tables.TokenTails.AsSpan( (probability - 1) * Vp9Tables.TokenTailSize, Vp9Tables.TokenTailSize );
		if ( reader.Read( tail[0] ) == 0 )
		{
			if ( reader.Read( tail[1] ) == 0 )
			{
				magnitude = 2;
				return 2;
			}

			magnitude = 3;
			return 3 + reader.Read( tail[2] );
		}

		if ( reader.Read( tail[3] ) == 0 )
		{
			magnitude = 4;
			return reader.Read( tail[4] ) == 0 ? 5 + reader.ReadBits( Vp9Tables.FirstCategory ) : 7 + reader.ReadBits( Vp9Tables.SecondCategory );
		}

		magnitude = 5;
		if ( reader.Read( tail[5] ) == 0 )
			return reader.Read( tail[6] ) == 0 ? 11 + reader.ReadBits( Vp9Tables.ThirdCategory ) : 19 + reader.ReadBits( Vp9Tables.FourthCategory );
		return reader.Read( tail[7] ) == 0 ? 35 + reader.ReadBits( Vp9Tables.FifthCategory ) : 67 + reader.ReadBits( Vp9Tables.SixthCategory );
	}
}
