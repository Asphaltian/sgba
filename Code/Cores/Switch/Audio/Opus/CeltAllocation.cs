namespace Emulotl.Switch;

public sealed class CeltAllocation
{
	private const int Bit = 8;
	private const int VectorCount = 11;
	private const int Steps = 6;
	private const int MaximumFineBits = 8;
	private const int FineOffset = 21;

	private static readonly byte[] _uniformCosts = [0, 8, 13, 16, 19, 21, 23, 24, 26, 27, 28, 29, 30, 31, 32, 32, 33, 34, 34, 35, 36, 36, 37, 37];

	public readonly int[] Shapes = new int[CeltFrame.Bands];
	public readonly int[] FineBits = new int[CeltFrame.Bands];
	public readonly bool[] IsFineLate = new bool[CeltFrame.Bands];

	private readonly int[] _lower = new int[CeltFrame.Bands];
	private readonly int[] _step = new int[CeltFrame.Bands];
	private readonly int[] _minimum = new int[CeltFrame.Bands];
	private readonly int[] _tilt = new int[CeltFrame.Bands];

	private CeltFrame _frame;
	private int _total;
	private int _used;
	private int _intensityCost;

	public int Coded { get; private set; }
	public int Intensity { get; private set; }
	public bool IsDual { get; private set; }
	public int Balance { get; private set; }

	public void Read( CeltFrame frame, int trim, int total )
	{
		_frame = frame;
		_total = Math.Max( total, 0 );

		int skipCost = Reserve( Bit );
		int dualCost = 0;
		_intensityCost = 0;
		if ( frame.Channels == 2 )
		{
			_intensityCost = Reserve( _uniformCosts[frame.Last - frame.First] );
			dualCost = _intensityCost > 0 ? Reserve( Bit ) : 0;
		}

		SetTilt( trim );
		int firstSkip = ChooseVectors();
		Interpolate();
		SkipBands( firstSkip, skipCost );
		ReadStereo( dualCost );
		ShareRest();
		SplitFineBits();
	}

	private int Reserve( int cost )
	{
		if ( cost > _total )
			return 0;

		_total -= cost;
		return cost;
	}

	private void SetTilt( int trim )
	{
		for ( int band = _frame.First; band < _frame.Last; band++ )
		{
			int width = _frame.Width( band );
			_minimum[band] = Math.Max( _frame.Channels * Bit, 3 * width * Bit >> 4 );
			_tilt[band] = _frame.Channels * width * (trim - 5 - _frame.Scale) * (_frame.Last - band - 1) * Bit >> 6;
			if ( width == 1 )
				_tilt[band] -= _frame.Channels * Bit;
		}
	}

	private int VectorBits( int vector, int band )
	{
		int bits = _frame.Channels * _frame.Width( band ) * CeltTables.Allocations[vector * CeltFrame.Bands + band] >> 2;
		return bits > 0 ? Math.Max( 0, bits + _tilt[band] ) : 0;
	}

	private int ChooseVectors()
	{
		int low = 1;
		int high = VectorCount - 1;
		while ( low <= high )
		{
			int middle = low + high >> 1;
			for ( int band = _frame.First; band < _frame.Last; band++ )
				_lower[band] = VectorBits( middle, band ) + _frame.Boosts[band];

			if ( Sum( 0 ) > _total )
				high = middle - 1;
			else
				low = middle + 1;
		}

		int firstSkip = _frame.First;
		for ( int band = _frame.First; band < _frame.Last; band++ )
		{
			int boost = _frame.Boosts[band];
			int lower = VectorBits( low - 1, band ) + (low > 1 ? boost : 0);
			int upper = (low < VectorCount ? VectorBits( low, band ) : Tilted( band )) + boost;
			_lower[band] = lower;
			_step[band] = Math.Max( 0, upper - lower );
			if ( boost > 0 )
				firstSkip = band;
		}

		return firstSkip;
	}

	private int Tilted( int band ) => _frame.Limits[band] > 0 ? Math.Max( 0, _frame.Limits[band] + _tilt[band] ) : 0;

	private int Sum( int step )
	{
		int sum = 0;
		bool isReached = false;
		for ( int band = _frame.Last - 1; band >= _frame.First; band-- )
			sum += Assign( band, step, ref isReached );
		return sum;
	}

	private int Assign( int band, int step, ref bool isReached )
	{
		int bits = _lower[band] + (step == 0 ? 0 : step * _step[band] >> Steps);
		isReached |= bits >= _minimum[band];
		if ( !isReached )
			bits = bits >= _frame.Channels * Bit ? _frame.Channels * Bit : 0;
		return Math.Min( bits, _frame.Limits[band] );
	}

	private void Interpolate()
	{
		int low = 0;
		int high = 1 << Steps;
		for ( int i = 0; i < Steps; i++ )
		{
			int middle = low + high >> 1;
			if ( Sum( middle ) > _total )
				high = middle;
			else
				low = middle;
		}

		_used = 0;
		bool isReached = false;
		for ( int band = _frame.Last - 1; band >= _frame.First; band-- )
			_used += Shapes[band] = Assign( band, low, ref isReached );
	}

	private void SkipBands( int firstSkip, int skipCost )
	{
		int floor = _frame.Channels * Bit;
		int start = CeltTables.Edges[_frame.First];
		for ( Coded = _frame.Last; ; Coded-- )
		{
			int band = Coded - 1;
			if ( band <= firstSkip )
			{
				_total += skipCost;
				return;
			}

			int left = _total - _used;
			int width = CeltTables.Edges[Coded] - start;
			int share = left / width;
			int rest = Math.Max( left - width * share - (CeltTables.Edges[band] - start), 0 );
			int bits = Shapes[band] + share * (CeltTables.Edges[Coded] - CeltTables.Edges[band]) + rest;
			if ( bits >= Math.Max( _minimum[band], floor + Bit ) )
			{
				if ( _frame.Reader.ReadFlag( 1 ) )
					return;

				_used += Bit;
				bits -= Bit;
			}

			_used -= Shapes[band] + _intensityCost;
			if ( _intensityCost > 0 )
				_intensityCost = _uniformCosts[band - _frame.First];
			Shapes[band] = bits >= floor ? floor : 0;
			_used += _intensityCost + Shapes[band];
		}
	}

	private void ReadStereo( int dualCost )
	{
		Intensity = _intensityCost > 0 ? _frame.First + _frame.Reader.ReadUniform( Coded + 1 - _frame.First ) : 0;
		if ( Intensity <= _frame.First )
		{
			_total += dualCost;
			dualCost = 0;
		}

		IsDual = dualCost > 0 && _frame.Reader.ReadFlag( 1 );
	}

	private void ShareRest()
	{
		int left = _total - _used;
		int width = CeltTables.Edges[Coded] - CeltTables.Edges[_frame.First];
		int share = left / width;
		left -= width * share;
		for ( int band = _frame.First; band < Coded; band++ )
		{
			int size = CeltTables.Edges[band + 1] - CeltTables.Edges[band];
			int extra = Math.Min( left, size );
			Shapes[band] += share * size + extra;
			left -= extra;
		}
	}

	private void SplitFineBits()
	{
		int channels = _frame.Channels;
		Balance = 0;
		for ( int band = _frame.First; band < Coded; band++ )
		{
			int bits = Shapes[band] + Balance;
			int excess = _frame.Width( band ) > 1 ? SplitBand( band, bits ) : KeepSign( band, bits );
			if ( excess > 0 )
			{
				int extra = Math.Min( excess / (channels * Bit), MaximumFineBits - FineBits[band] );
				FineBits[band] += extra;
				IsFineLate[band] = extra * channels * Bit >= excess - Balance;
				excess -= extra * channels * Bit;
			}

			Balance = excess;
		}

		for ( int band = Coded; band < _frame.Last; band++ )
		{
			FineBits[band] = Shapes[band] / (channels * Bit);
			Shapes[band] = 0;
			IsFineLate[band] = FineBits[band] < 1;
		}
	}

	private int KeepSign( int band, int bits )
	{
		int excess = Math.Max( 0, bits - _frame.Channels * Bit );
		Shapes[band] = bits - excess;
		FineBits[band] = 0;
		IsFineLate[band] = true;
		return excess;
	}

	private int SplitBand( int band, int bits )
	{
		int channels = _frame.Channels;
		int width = _frame.Width( band );
		int excess = Math.Max( bits - _frame.Limits[band], 0 );
		bits -= excess;

		int parts = channels * width + (channels == 2 && width > 2 && !IsDual && band < Intensity ? 1 : 0);
		int cost = parts * (CeltTables.WidthLogs[band] + _frame.Scale * Bit);
		int offset = (cost >> 1) - parts * FineOffset;
		if ( width == 2 )
			offset += parts * Bit >> 2;
		if ( bits + offset < parts * 2 * Bit )
			offset += cost >> 2;
		else if ( bits + offset < parts * 3 * Bit )
			offset += cost >> 3;

		int fine = Math.Max( 0, bits + offset + parts * Bit / 2 ) / parts / Bit;
		if ( channels * fine > bits / Bit )
			fine = bits / (channels * Bit);
		fine = Math.Min( fine, MaximumFineBits );

		FineBits[band] = fine;
		IsFineLate[band] = fine * parts * Bit >= bits + offset;
		Shapes[band] = bits - channels * fine * Bit;
		return excess;
	}
}
