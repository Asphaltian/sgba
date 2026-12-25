using System.IO;

namespace Emulotl.Switch;

public sealed partial class Vp9Tile
{
	private const int NoPart = -1;
	private const int VectorMargin = 16 * 8;
	private const int VectorLimit = 1 << 14;
	private const int CellSpan = 64;
	private const int NearestCandidates = 2;
	private const int ClassBits = 10;

	private static ReadOnlySpan<byte> CandidateParts => [1, 2, 1, 3, 3, 2, 3, 3];

	private Vp9Vector _nearest;
	private Vp9Vector _near;
	private bool _hasNearest;
	private bool _needsNear;

	private bool TryGetCandidate( int size, int index, out int cell, out bool isSameColumn )
	{
		int offset = (size * Vp9Tables.CandidateCount + index) * 2;
		int row = _row + Vp9Tables.CandidateOffsets[offset];
		int column = _column + Vp9Tables.CandidateOffsets[offset + 1];
		isSameColumn = column == _column;
		cell = 0;
		if ( row < 0 || row >= _frame.Rows || column < _firstColumn || column >= _endColumn )
			return false;

		cell = _frame.Cells[row * _frame.Columns + column];
		return true;
	}

	private int GetVectorModeContext( int size )
	{
		int weight = 0;
		for ( int i = 0; i < NearestCandidates; i++ )
		{
			if ( TryGetCandidate( size, i, out int cell, out _ ) )
				weight += Vp9Tables.VectorModeWeights[(int)_frame.Blocks[cell].Mode];
		}

		return Vp9Tables.VectorModeContexts[weight];
	}

	private bool AddCandidate( Vp9Vector vector )
	{
		if ( !_hasNearest )
		{
			_nearest = vector;
			_hasNearest = true;
			return !_needsNear;
		}

		if ( vector == _nearest )
			return false;

		_near = vector;
		return true;
	}

	private void FindVectors( int size, int reference, bool needsNear, int part )
	{
		_nearest = default;
		_near = default;
		_hasNearest = false;
		_needsNear = needsNear;
		SearchVectors( size, reference, part );
		_nearest = Limit( _nearest );
		_near = Limit( _near );
	}

	private Vp9Vector Limit( Vp9Vector vector )
	{
		int column = Math.Clamp( vector.Column, -_column * CellSpan - VectorMargin, (_frame.Columns - _width - _column) * CellSpan + VectorMargin );
		int row = Math.Clamp( vector.Row, -_row * CellSpan - VectorMargin, (_frame.Rows - _height - _row) * CellSpan + VectorMargin );
		return new Vp9Vector( (short)row, (short)column );
	}

	private void SearchVectors( int size, int reference, int part )
	{
		bool hasCandidates = false;
		for ( int i = 0; i < Vp9Tables.CandidateCount; i++ )
		{
			if ( !TryGetCandidate( size, i, out int cell, out bool isSameColumn ) )
				continue;

			hasCandidates = true;
			ref readonly Vp9Block candidate = ref _frame.Blocks[cell];
			if ( !candidate.Uses( reference ) )
				continue;

			bool isSecond = candidate.FirstReference != reference;
			Vp9Vector vector = isSecond ? candidate.Second : candidate.First;
			if ( part != NoPart && i < NearestCandidates && candidate.IsSplit )
				vector = _frame.SplitVectors[cell * Vp9Frame.SplitVectorCount + CandidateParts[part * 2 + (isSameColumn ? 1 : 0)] * 2 + (isSecond ? 1 : 0)];
			if ( AddCandidate( vector ) )
				return;
		}

		bool usesPrevious = _parameters.UsesPreviousVectors;
		Vp9Vector previousFirst = default;
		Vp9Vector previousSecond = default;
		int previousFirstReference = NoReference;
		int previousSecondReference = NoReference;
		if ( usesPrevious )
		{
			_frame.ReadPreviousVectors( _cell, out previousFirst, out previousSecond, out previousFirstReference, out previousSecondReference );
			if ( previousFirstReference == reference )
			{
				if ( AddCandidate( previousFirst ) )
					return;
			}
			else if ( previousSecondReference == reference && AddCandidate( previousSecond ) )
			{
				return;
			}
		}

		for ( int i = 0; hasCandidates && i < Vp9Tables.CandidateCount; i++ )
		{
			if ( !TryGetCandidate( size, i, out int cell, out _ ) )
				continue;

			ref readonly Vp9Block candidate = ref _frame.Blocks[cell];
			if ( candidate.IsInter && AddOther( candidate.First, candidate.Second, candidate.FirstReference, candidate.SecondReference, reference ) )
				return;
		}

		if ( usesPrevious )
			AddOther( previousFirst, previousSecond, previousFirstReference, previousSecondReference, reference );
	}

	private bool AddOther( Vp9Vector first, Vp9Vector second, int firstReference, int secondReference, int reference )
	{
		if ( firstReference > 0 && firstReference != reference && AddCandidate( Align( first, firstReference, reference ) ) )
			return true;
		return secondReference > 0 && secondReference != reference && second != first && AddCandidate( Align( second, secondReference, reference ) );
	}

	private Vp9Vector Align( Vp9Vector vector, int source, int target )
		=> _parameters.GetSignBias( source ) == _parameters.GetSignBias( target ) ? vector : vector.Negate();

	private Vp9Vector FindSplitVector( int size, int reference, bool isNear, int part, ReadOnlySpan<Vp9Vector> vectors, int offset )
	{
		FindVectors( size, reference, isNear, part );
		if ( part == 0 )
			return isNear ? _near : _nearest;

		Vp9Vector closest = vectors[(part == 3 ? 4 : 0) + offset];
		if ( !isNear )
			return closest;

		if ( part == 3 )
		{
			if ( vectors[2 + offset] != closest )
				return vectors[2 + offset];
			if ( vectors[offset] != closest )
				return vectors[offset];
		}

		return _nearest != closest ? _nearest : _near != closest ? _near : default;
	}

	private Vp9Vector ReadVector( Vp9Vector start )
	{
		const int Joint = Vp9Layout.Probability.Joint;
		int joint = _reader.Read( _probabilities[Joint] ) == 0 ? 0
			: _reader.Read( _probabilities[Joint + 1] ) == 0 ? 1
			: 2 + _reader.Read( _probabilities[Joint + 2] );
		_counts[Vp9Layout.Count.Joint + joint]++;
		bool isPrecise = _parameters.IsPrecise && start.IsShort;
		int row = start.Row + (joint >= 2 ? ReadComponent( 0, isPrecise ) : 0);
		int column = start.Column + ((joint & 1) != 0 ? ReadComponent( 1, isPrecise ) : 0);
		if ( Math.Abs( row ) >= VectorLimit || Math.Abs( column ) >= VectorLimit )
			throw new InvalidDataException( "A motion vector is too long" );
		return new Vp9Vector( (short)row, (short)column );
	}

	private int ReadComponent( int component, bool isPrecise )
	{
		int sign = ReadCounted( Vp9Layout.Probability.Sign + component, Vp9Layout.Count.Sign + component * 2 );
		int length = ReadClass( Vp9Layout.Probability.Class + component * ClassBits );
		_counts[Vp9Layout.Count.Class + component * (ClassBits + 1) + length]++;

		int whole = 0;
		int start = 0;
		int fractionProbability;
		int fractionCount;
		if ( length == 0 )
		{
			whole = ReadCounted( Vp9Layout.Probability.FirstClass + component, Vp9Layout.Count.FirstClass + component * 2 );
			fractionProbability = Vp9Layout.Probability.FirstClassFraction + (component * 2 + whole) * 3;
			fractionCount = Vp9Layout.Count.FirstClassFraction + (component * 2 + whole) * 4;
		}
		else
		{
			for ( int i = 0; i < length; i++ )
				whole |= ReadCounted( Vp9Layout.Probability.Bit + component * ClassBits + i, Vp9Layout.Count.Bit + (component * ClassBits + i) * 2 ) << i;
			start = 2 << length + 2;
			fractionProbability = Vp9Layout.Probability.Fraction + component * 3;
			fractionCount = Vp9Layout.Count.Fraction + component * 4;
		}

		int fraction = _reader.Read( _probabilities[fractionProbability] ) == 0 ? 0
			: _reader.Read( _probabilities[fractionProbability + 1] ) == 0 ? 1
			: 2 + _reader.Read( _probabilities[fractionProbability + 2] );
		_counts[fractionCount + fraction]++;

		int precisionProbability = (length == 0 ? Vp9Layout.Probability.FirstClassPrecision : Vp9Layout.Probability.Precision) + component;
		int precisionCount = (length == 0 ? Vp9Layout.Count.FirstClassPrecision : Vp9Layout.Count.Precision) + component * 2;
		int last = isPrecise ? _reader.Read( _probabilities[precisionProbability] ) : 1;
		_counts[precisionCount + last]++;

		int magnitude = start + (whole << 3 | fraction << 1 | last) + 1;
		return sign != 0 ? -magnitude : magnitude;
	}

	private int ReadClass( int first )
	{
		if ( _reader.Read( _probabilities[first] ) == 0 )
			return 0;
		if ( _reader.Read( _probabilities[first + 1] ) == 0 )
			return 1;
		if ( _reader.Read( _probabilities[first + 2] ) == 0 )
			return 2 + _reader.Read( _probabilities[first + 3] );
		if ( _reader.Read( _probabilities[first + 4] ) == 0 )
			return 4 + _reader.Read( _probabilities[first + 5] );
		if ( _reader.Read( _probabilities[first + 6] ) == 0 )
			return 6;
		return _reader.Read( _probabilities[first + 7] ) == 0 ? 7 + _reader.Read( _probabilities[first + 8] ) : 9 + _reader.Read( _probabilities[first + 9] );
	}
}
