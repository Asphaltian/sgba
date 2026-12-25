using System.IO;

namespace Emulotl.Switch;

public sealed partial class Vp9Tile
{
	private const int ModeProbabilities = 8;
	private const int KeyModeStride = ModeProbabilities * 10;
	private const int ModeCount = 10;
	private const int NoFilter = 3;
	private const int NoReference = -1;
	private const int Last = 1;
	private const int Golden = 2;
	private const int Alternate = 3;

	private void ReadIntraFrameBlock( ref Vp9Block block, int width, int height )
	{
		block.Segment = ReadIntraSegment( width, height );
		block.IsSkipped = ReadSkip( block.Segment );
		block.Transform = ReadTransform( block.Size, true );
		block.SecondReference = NoReference;
		uint modes = 0;
		for ( int part = 0; part < 4; part++ )
		{
			int source = block.GetSource( part );
			Vp9Mode mode;
			if ( source != part )
			{
				mode = (Vp9Mode)(modes >> source * 8 & 0xFF);
			}
			else
			{
				int above = part >= 2 ? (int)(modes >> (part - 2) * 8 & 0xFF) : _hasAbove ? (int)_above.GetMode( part + 2 ) : 0;
				int left = (part & 1) != 0 ? (int)(modes >> (part - 1) * 8 & 0xFF) : _hasLeft ? (int)_left.GetMode( part + 1 ) : 0;
				mode = ReadIntraMode( Vp9Layout.Probability.KeyMode + above * KeyModeStride + left * ModeProbabilities, Vp9Layout.Probability.KeyModeLast + above * ModeCount + left );
			}

			modes |= (uint)mode << part * 8;
			block.Mode = mode;
		}

		block.SplitModes = modes;
		block.ChromaMode = ReadIntraMode( Vp9Layout.Probability.KeyChromaMode + (int)block.Mode * ModeProbabilities, Vp9Layout.Probability.KeyChromaModeLast + (int)block.Mode );
	}

	private void ReadInterFrameBlock( ref Vp9Block block, int width, int height )
	{
		block.Segment = ReadInterSegment( ref block, width, height );
		block.IsSkipped = ReadSkip( block.Segment );
		bool isInter = ReadIsInter( block.Segment );
		block.Transform = ReadTransform( block.Size, !block.IsSkipped || !isInter );
		if ( isInter )
			ReadInterBlock( ref block );
		else
			ReadIntraBlock( ref block );
	}

	private void ReadIntraBlock( ref Vp9Block block )
	{
		block.SecondReference = NoReference;
		block.Filter = NoFilter;
		int group = Vp9Tables.BlockGroups[block.Size];
		uint modes = 0;
		for ( int part = 0; part < 4; part++ )
		{
			int source = block.GetSource( part );
			Vp9Mode mode;
			if ( source != part )
			{
				mode = (Vp9Mode)(modes >> source * 8 & 0xFF);
			}
			else
			{
				mode = ReadIntraMode( Vp9Layout.Probability.Mode + group * ModeProbabilities, Vp9Layout.Probability.ModeLast + group );
				_counts[Vp9Layout.Count.Mode + group * ModeCount + (int)mode]++;
			}

			modes |= (uint)mode << part * 8;
			block.Mode = mode;
		}

		block.SplitModes = modes;
		block.ChromaMode = ReadIntraMode( Vp9Layout.Probability.ChromaMode + (int)block.Mode * ModeProbabilities, Vp9Layout.Probability.ChromaModeLast + (int)block.Mode );
		_counts[Vp9Layout.Count.ChromaMode + (int)block.Mode * ModeCount + (int)block.ChromaMode]++;
	}

	private Vp9Mode ReadIntraMode( int first, int last )
	{
		if ( _reader.Read( _probabilities[first] ) == 0 )
			return Vp9Mode.Flat;
		if ( _reader.Read( _probabilities[first + 1] ) == 0 )
			return Vp9Mode.Gradient;
		if ( _reader.Read( _probabilities[first + 2] ) == 0 )
			return Vp9Mode.Vertical;
		if ( _reader.Read( _probabilities[first + 3] ) == 0 )
		{
			if ( _reader.Read( _probabilities[first + 4] ) == 0 )
				return Vp9Mode.Horizontal;
			return _reader.Read( _probabilities[first + 5] ) == 0 ? Vp9Mode.DownRight : Vp9Mode.VerticalRight;
		}

		if ( _reader.Read( _probabilities[first + 6] ) == 0 )
			return Vp9Mode.DownLeft;
		if ( _reader.Read( _probabilities[first + 7] ) == 0 )
			return Vp9Mode.VerticalLeft;
		return _reader.Read( _probabilities[last] ) == 0 ? Vp9Mode.HorizontalDown : Vp9Mode.HorizontalUp;
	}

	private byte ReadSegment()
	{
		const int Tree = Vp9Layout.Probability.SegmentTree;
		int high = _reader.Read( _probabilities[Tree] );
		int middle = _reader.Read( _probabilities[Tree + 1 + high] );
		return (byte)(high * 4 + middle * 2 + _reader.Read( _probabilities[Tree + 3 + high * 2 + middle] ));
	}

	private void KeepSegments( int width, int height )
	{
		for ( int y = 0, cell = _cell; y < height; y++, cell += _frame.Columns )
			_frame.PreviousSegments.AsSpan( cell, width ).CopyTo( _frame.Segments.AsSpan( cell, width ) );
	}

	private void WriteSegments( byte segment, int width, int height )
	{
		for ( int y = 0, cell = _cell; y < height; y++, cell += _frame.Columns )
			_frame.Segments.AsSpan( cell, width ).Fill( segment );
	}

	private byte ReadIntraSegment( int width, int height )
	{
		if ( !_parameters.HasSegments )
			return 0;

		if ( !_parameters.UpdatesSegments )
		{
			KeepSegments( width, height );
			return 0;
		}

		byte segment = ReadSegment();
		WriteSegments( segment, width, height );
		return segment;
	}

	private byte ReadInterSegment( ref Vp9Block block, int width, int height )
	{
		if ( !_parameters.HasSegments )
			return 0;

		byte predicted = byte.MaxValue;
		for ( int y = 0, cell = _cell; y < height; y++, cell += _frame.Columns )
		{
			foreach ( byte segment in _frame.PreviousSegments.AsSpan( cell, width ) )
				predicted = Math.Min( predicted, segment );
		}

		if ( !_parameters.UpdatesSegments )
		{
			KeepSegments( width, height );
			return predicted;
		}

		if ( _parameters.PredictsSegments )
		{
			int context = (_above.IsSegmentPredicted ? 1 : 0) + (_left.IsSegmentPredicted ? 1 : 0);
			block.IsSegmentPredicted = _reader.Read( _probabilities[Vp9Layout.Probability.SegmentPrediction + context] ) != 0;
		}

		byte result = block.IsSegmentPredicted ? predicted : ReadSegment();
		WriteSegments( result, width, height );
		return result;
	}

	private bool ReadSkip( int segment )
	{
		if ( _parameters.HasFeature( segment, Vp9SegmentFeatures.Skip ) )
			return true;

		int context = (_above.IsSkipped ? 1 : 0) + (_left.IsSkipped ? 1 : 0);
		return ReadCounted( Vp9Layout.Probability.Skip + context, Vp9Layout.Count.Skip + context * 2 ) != 0;
	}

	private bool ReadIsInter( int segment )
	{
		if ( _parameters.HasFeature( segment, Vp9SegmentFeatures.Reference ) )
			return _parameters.GetFeature( segment, 2 ) != 0;

		bool isAboveIntra = _hasAbove && !_above.IsInter;
		bool isLeftIntra = _hasLeft && !_left.IsInter;
		int context = isAboveIntra && isLeftIntra ? 3 : !isAboveIntra && !isLeftIntra ? 0 : _hasAbove && _hasLeft ? 1 : 2;
		return ReadCounted( Vp9Layout.Probability.Inter + context, Vp9Layout.Count.Inter + context * 2 ) != 0;
	}

	private byte ReadTransform( int size, bool canSelect )
	{
		int largest = Vp9Tables.LargestTransforms[size];
		if ( !canSelect || _parameters.TransformMode != Vp9Parameters.SelectedTransform || largest == 0 )
			return (byte)Math.Min( largest, Math.Min( _parameters.TransformMode, LargestTransform ) );

		int above = _hasAbove && !_above.IsSkipped ? _above.Transform : largest;
		int left = _hasLeft && !_left.IsSkipped ? _left.Transform : largest;
		if ( !_hasLeft )
			left = above;
		if ( !_hasAbove )
			above = left;
		int context = above + left > largest ? 1 : 0;
		(int probability, int count) = largest switch
		{
			1 => (Vp9Layout.Probability.SmallTransform, Vp9Layout.Count.SmallTransform),
			2 => (Vp9Layout.Probability.MediumTransform, Vp9Layout.Count.MediumTransform),
			_ => (Vp9Layout.Probability.LargeTransform, Vp9Layout.Count.LargeTransform),
		};
		probability += context * largest;
		int transform = 0;
		while ( transform < largest && _reader.Read( _probabilities[probability + transform] ) != 0 )
			transform++;
		_counts[count + context * (largest + 1) + transform]++;
		return (byte)transform;
	}

	private void ReadInterBlock( ref Vp9Block block )
	{
		ReadReferences( ref block );
		bool isCompound = block.IsCompound;
		int context = GetVectorModeContext( block.Size );
		if ( _parameters.HasFeature( block.Segment, Vp9SegmentFeatures.Skip ) )
		{
			if ( block.IsSplit )
				throw new InvalidDataException( "A skipped segment has small blocks" );
			block.Mode = Vp9Mode.Still;
			block.Filter = ReadFilter();
			return;
		}

		if ( !block.IsSplit )
			block.Mode = ReadVectorMode( context );

		Vp9Vector firstBase = default;
		Vp9Vector secondBase = default;
		if ( block.Mode != Vp9Mode.Still )
		{
			bool isNear = block.Mode == Vp9Mode.Near;
			firstBase = FindBase( block, block.FirstReference, isNear );
			if ( isCompound )
				secondBase = FindBase( block, block.SecondReference, isNear );
		}

		block.Filter = ReadFilter();
		if ( block.IsSplit )
		{
			ReadSplitVectors( ref block, context, firstBase, secondBase );
			return;
		}

		if ( block.Mode == Vp9Mode.New )
		{
			firstBase = ReadVector( firstBase );
			if ( isCompound )
				secondBase = ReadVector( secondBase );
		}

		block.First = firstBase;
		block.Second = secondBase;
	}

	private Vp9Vector FindBase( in Vp9Block block, int reference, bool isNear )
	{
		FindVectors( block.Size, reference, isNear, NoPart );
		return (isNear ? _near : _nearest).Reduce( _parameters.IsPrecise );
	}

	private void ReadSplitVectors( ref Vp9Block block, int context, Vp9Vector firstBase, Vp9Vector secondBase )
	{
		Span<Vp9Vector> vectors = _frame.SplitVectors.AsSpan( _cell * Vp9Frame.SplitVectorCount, Vp9Frame.SplitVectorCount );
		int width = block.HasColumns ? 1 : 2;
		int height = block.HasRows ? 1 : 2;
		bool isCompound = block.IsCompound;
		for ( int row = 0; row < 2; row += height )
		{
			for ( int column = 0; column < 2; column += width )
			{
				int part = row * 2 + column;
				block.Mode = ReadVectorMode( context );
				Vp9Vector first = default;
				Vp9Vector second = default;
				if ( block.Mode == Vp9Mode.New )
				{
					first = ReadVector( firstBase );
					if ( isCompound )
						second = ReadVector( secondBase );
				}
				else if ( block.Mode != Vp9Mode.Still )
				{
					first = FindSplitVector( block.Size, block.FirstReference, block.Mode == Vp9Mode.Near, part, vectors, 0 );
					if ( isCompound )
						second = FindSplitVector( block.Size, block.SecondReference, block.Mode == Vp9Mode.Near, part, vectors, 1 );
				}

				for ( int y = row; y < row + height; y++ )
				{
					for ( int x = column; x < column + width; x++ )
					{
						vectors[(y * 2 + x) * 2] = first;
						vectors[(y * 2 + x) * 2 + 1] = second;
					}
				}
			}
		}

		block.First = vectors[6];
		block.Second = vectors[7];
	}

	private Vp9Mode ReadVectorMode( int context )
	{
		int probability = Vp9Layout.Probability.VectorMode + context * 4;
		Span<uint> counts = _counts.AsSpan( Vp9Layout.Count.VectorMode + context * 6, 6 );
		if ( _reader.Read( _probabilities[probability] ) == 0 )
		{
			counts[0]++;
			return Vp9Mode.Still;
		}

		counts[1]++;
		if ( _reader.Read( _probabilities[probability + 1] ) == 0 )
		{
			counts[2]++;
			return Vp9Mode.Nearest;
		}

		counts[3]++;
		int isNew = _reader.Read( _probabilities[probability + 2] );
		counts[4 + isNew]++;
		return isNew != 0 ? Vp9Mode.New : Vp9Mode.Near;
	}

	private byte ReadFilter()
	{
		if ( _parameters.Filter != Vp9Parameters.SwitchedFilter )
			return (byte)_parameters.Filter;

		int left = _hasLeft ? _left.Filter : NoFilter;
		int above = _hasAbove ? _above.Filter : NoFilter;
		int context = left == above || above == NoFilter ? left : left == NoFilter ? above : NoFilter;
		int probability = Vp9Layout.Probability.Filter + context * 2;
		int filter = _reader.Read( _probabilities[probability] ) == 0 ? 0 : 1 + _reader.Read( _probabilities[probability + 1] );
		_counts[Vp9Layout.Count.Filter + context * 3 + filter]++;
		return (byte)filter;
	}

	private void ReadReferences( ref Vp9Block block )
	{
		block.SecondReference = NoReference;
		if ( _parameters.HasFeature( block.Segment, Vp9SegmentFeatures.Reference ) )
		{
			block.FirstReference = (sbyte)_parameters.GetFeature( block.Segment, 2 );
			return;
		}

		Vp9ReferenceMode mode = _parameters.ReferenceMode;
		if ( mode == Vp9ReferenceMode.Selected )
		{
			int context = GetCompoundContext();
			mode = (Vp9ReferenceMode)ReadCounted( Vp9Layout.Probability.Compound + context, Vp9Layout.Count.Compound + context * 2 );
		}

		if ( mode == Vp9ReferenceMode.Compound )
		{
			int context = GetVariableReferenceContext();
			int bit = ReadCounted( Vp9Layout.Probability.CompoundReference + context, Vp9Layout.Count.CompoundReference + context * 2 );
			sbyte fixedReference = (sbyte)_parameters.FixedReference;
			sbyte variable = (sbyte)(bit != 0 ? _parameters.SecondVariableReference : _parameters.FirstVariableReference);
			bool isFixedSecond = _parameters.GetSignBias( fixedReference ) != 0;
			block.FirstReference = isFixedSecond ? variable : fixedReference;
			block.SecondReference = isFixedSecond ? fixedReference : variable;
			return;
		}

		int firstContext = GetLastContext();
		if ( ReadCounted( Vp9Layout.Probability.SingleReference + firstContext * 2, Vp9Layout.Count.SingleReference + firstContext * 4 ) == 0 )
		{
			block.FirstReference = Last;
			return;
		}

		int secondContext = GetGoldenContext();
		int isAlternate = ReadCounted( Vp9Layout.Probability.SingleReference + secondContext * 2 + 1, Vp9Layout.Count.SingleReference + secondContext * 4 + 2 );
		block.FirstReference = (sbyte)(Golden + isAlternate);
	}

	private int GetCompoundContext()
	{
		int fixedReference = _parameters.FixedReference;
		if ( !_hasAbove && !_hasLeft )
			return 1;

		if ( !_hasAbove || !_hasLeft )
		{
			ref readonly Vp9Block edge = ref _hasAbove ? ref _above : ref _left;
			return edge.IsCompound ? 3 : edge.FirstReference == fixedReference ? 1 : 0;
		}

		if ( _above.IsCompound && _left.IsCompound )
			return 4;
		if ( !_above.IsCompound && !_left.IsCompound )
			return _above.FirstReference == fixedReference != (_left.FirstReference == fixedReference) ? 1 : 0;

		ref readonly Vp9Block single = ref _above.IsCompound ? ref _left : ref _above;
		return single.FirstReference == fixedReference || !single.IsInter ? 3 : 2;
	}

	private int GetVariableReference( in Vp9Block block )
		=> block.IsCompound && _parameters.GetSignBias( _parameters.FixedReference ) == 0 ? block.SecondReference : block.FirstReference;

	private int GetVariableReferenceContext()
	{
		int second = _parameters.SecondVariableReference;
		if ( !_hasAbove && !_hasLeft )
			return 2;

		if ( !_hasAbove || !_hasLeft )
		{
			ref readonly Vp9Block edge = ref _hasAbove ? ref _above : ref _left;
			return !edge.IsInter ? 2 : GetVariableReference( edge ) == second ? 0 : edge.IsCompound ? 4 : 3;
		}

		if ( !_above.IsInter && !_left.IsInter )
			return 2;

		if ( !_above.IsInter || !_left.IsInter )
			return GetVariableReference( _above.IsInter ? _above : _left ) == second ? 1 : 3;

		int above = GetVariableReference( _above );
		int left = GetVariableReference( _left );
		if ( above == left && above == second )
			return 0;

		if ( !_above.IsCompound && !_left.IsCompound )
		{
			int fixedReference = _parameters.FixedReference;
			int first = _parameters.FirstVariableReference;
			if ( above == fixedReference && left == first || left == fixedReference && above == first )
				return 4;
			return above == left ? 3 : 1;
		}

		if ( _above.IsCompound && _left.IsCompound )
			return above == left ? 4 : 2;

		int compound = _above.IsCompound ? above : left;
		int single = _above.IsCompound ? left : above;
		return compound == second && single != second ? 1 : single == second && compound != second ? 2 : 4;
	}

	private int GetLastContext()
	{
		if ( !_hasAbove && !_hasLeft )
			return 2;

		bool isAboveInter = _hasAbove && _above.IsInter;
		bool isLeftInter = _hasLeft && _left.IsInter;
		if ( !isAboveInter && !isLeftInter )
			return 2;

		if ( !isAboveInter || !isLeftInter )
		{
			ref readonly Vp9Block edge = ref isAboveInter ? ref _above : ref _left;
			int uses = edge.Uses( Last ) ? 1 : 0;
			return edge.IsCompound ? 1 + uses : 4 * uses;
		}

		if ( _above.IsCompound && _left.IsCompound )
			return _above.Uses( Last ) || _left.Uses( Last ) ? 2 : 1;
		if ( !_above.IsCompound && !_left.IsCompound )
			return (_above.FirstReference == Last ? 2 : 0) + (_left.FirstReference == Last ? 2 : 0);

		ref readonly Vp9Block single = ref _above.IsCompound ? ref _left : ref _above;
		ref readonly Vp9Block compound = ref _above.IsCompound ? ref _above : ref _left;
		return (single.FirstReference == Last ? 3 : 0) + (compound.Uses( Last ) ? 1 : 0);
	}

	private int GetGoldenContext()
	{
		if ( !_hasAbove && !_hasLeft )
			return 2;

		if ( !_hasAbove || !_hasLeft )
		{
			ref readonly Vp9Block edge = ref _hasAbove ? ref _above : ref _left;
			if ( !edge.IsInter || edge.FirstReference == Last && !edge.IsCompound )
				return 2;
			return edge.Uses( Golden ) ? edge.IsCompound ? 3 : 4 : 0;
		}

		if ( !_above.IsInter && !_left.IsInter )
			return 2;

		if ( !_above.IsInter || !_left.IsInter )
		{
			ref readonly Vp9Block edge = ref _above.IsInter ? ref _above : ref _left;
			if ( edge.IsCompound )
				return edge.Uses( Golden ) ? 3 : 1;
			return edge.FirstReference == Last ? 3 : edge.FirstReference == Golden ? 4 : 0;
		}

		if ( _above.IsCompound && _left.IsCompound )
		{
			if ( _above.FirstReference != _left.FirstReference || _above.SecondReference != _left.SecondReference )
				return 2;
			return _above.Uses( Golden ) ? 3 : 0;
		}

		if ( !_above.IsCompound && !_left.IsCompound )
		{
			int above = _above.FirstReference;
			int left = _left.FirstReference;
			if ( above == Last && left == Last )
				return 3;
			if ( above == Last || left == Last )
				return (above == Last ? left : above) == Golden ? 4 : 0;
			return (above == Golden ? 2 : 0) + (left == Golden ? 2 : 0);
		}

		ref readonly Vp9Block single = ref _above.IsCompound ? ref _left : ref _above;
		ref readonly Vp9Block compound = ref _above.IsCompound ? ref _above : ref _left;
		int golden = compound.Uses( Golden ) ? 1 : 0;
		return single.FirstReference switch
		{
			Golden => 3 + golden,
			Alternate => golden,
			_ => 1 + 2 * golden,
		};
	}
}
