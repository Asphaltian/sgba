using System.IO;

namespace Emulotl.Switch;

public sealed partial class Vp9Tile
{
	private const int SuperSize = 8;
	private const int LargestLevel = 3;
	private const int LargestTransform = 3;

	private readonly Vp9Frame _frame;
	private readonly Vp9Reader _reader = new();
	private readonly Vp9IntraPredictor _intra = new();
	private readonly Vp9InterPredictor _inter = new();
	private readonly Vp9Transform _transform = new();
	private readonly byte[] _leftPartitions = new byte[SuperSize];
	private readonly uint[] _counts = new uint[Vp9Layout.Count.Size];
	private readonly List<ArraySegment<byte>> _rows = [];

	private Vp9Parameters _parameters;
	private byte[] _probabilities;
	private int _firstColumn;
	private int _endColumn;
	private int _row;
	private int _column;
	private int _width;
	private int _height;
	private int _cell;
	private bool _hasAbove;
	private bool _hasLeft;
	private Vp9Block _above;
	private Vp9Block _left;
	private string _failure;

	public Action Run { get; }

	public Vp9Tile( Vp9Frame frame )
	{
		_frame = frame;
		Run = DecodeRows;
	}

	public void Begin( int column )
	{
		_parameters = _frame.Parameters;
		_probabilities = _frame.Probabilities;
		_firstColumn = GetStart( column, _frame.SuperColumns, _frame.Columns, _parameters.ColumnBits );
		_endColumn = GetStart( column + 1, _frame.SuperColumns, _frame.Columns, _parameters.ColumnBits );
		_failure = null;
		_rows.Clear();
		Array.Clear( _counts );
	}

	public void Add( ArraySegment<byte> data ) => _rows.Add( data );

	public void End()
	{
		if ( _failure is not null )
			throw new InvalidDataException( _failure );

		for ( int i = 0; i < _counts.Length; i++ )
			_frame.Counts[i] += _counts[i];
	}

	private static int GetStart( int index, int superBlocks, int cells, int bits ) => Math.Min( (index * superBlocks >> bits) * SuperSize, cells );

	private void DecodeRows()
	{
		try
		{
			for ( int i = 0; i < _rows.Count; i++ )
				Decode( _rows[i], GetStart( i, _frame.SuperRows, _frame.Rows, _parameters.RowBits ), GetStart( i + 1, _frame.SuperRows, _frame.Rows, _parameters.RowBits ) );
		}
		catch ( Exception exception ) when ( exception is InvalidDataException or IndexOutOfRangeException or ArgumentException )
		{
			_failure = exception.Message;
		}
	}

	private void Decode( ArraySegment<byte> data, int firstRow, int endRow )
	{
		_reader.Begin( data.Array, data.Offset, data.Count );
		for ( int row = firstRow; row < endRow; row += SuperSize )
		{
			Array.Clear( _leftPartitions );
			Array.Clear( _leftCoefficients );
			for ( int column = _firstColumn; column < _endColumn; column += SuperSize )
				DecodePartition( row, column, LargestLevel );
		}
	}

	private int ReadCounted( int probability, int count )
	{
		int bit = _reader.Read( _probabilities[probability] );
		_counts[count + bit]++;
		return bit;
	}

	private void DecodePartition( int row, int column, int level )
	{
		if ( row >= _frame.Rows || column >= _frame.Columns )
			return;

		int size = 1 << level;
		int half = size >> 1;
		bool hasRows = row + half < _frame.Rows;
		bool hasColumns = column + half < _frame.Columns;
		Vp9Partition partition = ReadPartition( row, column, level, hasRows, hasColumns );
		if ( partition == Vp9Partition.Split && level != 0 )
		{
			DecodePartition( row, column, level - 1 );
			DecodePartition( row, column + half, level - 1 );
			DecodePartition( row + half, column, level - 1 );
			DecodePartition( row + half, column + half, level - 1 );
			return;
		}

		int block = 3 + 3 * level - (int)partition;
		DecodeBlock( row, column, block );
		if ( level != 0 && partition == Vp9Partition.Horizontal && hasRows )
			DecodeBlock( row + half, column, block );
		else if ( level != 0 && partition == Vp9Partition.Vertical && hasColumns )
			DecodeBlock( row, column + half, block );

		_frame.AbovePartitions.AsSpan( column, size ).Fill( Vp9Tables.PartitionsAbove[block] );
		_leftPartitions.AsSpan( row & 7, size ).Fill( Vp9Tables.PartitionsLeft[block] );
	}

	private Vp9Partition ReadPartition( int row, int column, int level, bool hasRows, bool hasColumns )
	{
		int context = level * 4 + (_leftPartitions[row & 7] >> level & 1) * 2 + (_frame.AbovePartitions[column] >> level & 1);
		int probability = (_parameters.IsIntra ? Vp9Layout.Probability.KeyPartition : Vp9Layout.Probability.Partition) + context * 4;
		Vp9Partition partition;
		if ( hasRows && hasColumns && _reader.Read( _probabilities[probability] ) == 0 )
			partition = Vp9Partition.None;
		else if ( hasColumns && _reader.Read( _probabilities[probability + 1] ) == 0 )
			partition = Vp9Partition.Horizontal;
		else if ( hasRows && _reader.Read( _probabilities[probability + 2] ) == 0 )
			partition = Vp9Partition.Vertical;
		else
			partition = Vp9Partition.Split;

		_counts[Vp9Layout.Count.Partition + context * 4 + (int)partition]++;
		return partition;
	}

	private void DecodeBlock( int row, int column, int size )
	{
		_row = row;
		_column = column;
		_width = Vp9Tables.BlockWidths[size];
		_height = Vp9Tables.BlockHeights[size];
		_cell = row * _frame.Columns + column;
		_hasAbove = row > 0;
		_hasLeft = column > _firstColumn;
		_above = _hasAbove ? _frame.Blocks[_frame.Cells[_cell - _frame.Columns]] : default;
		_left = _hasLeft ? _frame.Blocks[_frame.Cells[_cell - 1]] : default;

		int width = Math.Min( _width, _frame.Columns - column );
		int height = Math.Min( _height, _frame.Rows - row );
		for ( int y = 0, cell = _cell; y < height; y++, cell += _frame.Columns )
			_frame.Cells.AsSpan( cell, width ).Fill( _cell );

		ref Vp9Block block = ref _frame.Blocks[_cell];
		block = default;
		block.Size = (byte)size;
		if ( _parameters.IsIntra )
		{
			ReadIntraFrameBlock( ref block, width, height );
		}
		else
		{
			ReadInterFrameBlock( ref block, width, height );
			_frame.WriteVectors( block, _cell, width, height );
		}

		if ( block.IsSkipped )
			ClearCoefficientContexts();

		if ( block.IsInter )
		{
			PredictInter( block );
			if ( !block.IsSkipped && !AddResidual( block ) && !block.IsSplit )
				block.IsSkipped = true;
		}
		else
		{
			AddResidual( block );
		}

		if ( _frame.LoopFilter.IsActive )
			_frame.LoopFilter.AddBlock( block, row, column, _width, _height );
	}

	private bool AddResidual( in Vp9Block block )
	{
		bool hasCoefficients = false;
		for ( int plane = 0; plane < Vp9Picture.PlaneCount; plane++ )
		{
			int unit = plane == 0 ? 2 : 1;
			int transform = plane == 0 ? block.Transform : Math.Min( block.Transform, Vp9Tables.LargestChromaTransforms[block.Size] );
			int step = 1 << transform;
			int width = _width * unit;
			int columns = Math.Min( width, (_frame.Columns - _column) * unit );
			int rows = Math.Min( _height * unit, (_frame.Rows - _row) * unit );
			byte[] pixels = _frame.Target.Planes[plane].Pixels;
			int stride = _frame.Target.Planes[plane].Stride;
			int start = (_row * stride + _column) * unit * 4;
			int kind = 0;
			for ( int y = 0; y < rows; y += step )
			{
				for ( int x = 0; x < columns; x += step )
				{
					int position = start + (y * stride + x) * 4;
					if ( !block.IsInter )
					{
						Vp9Mode mode = plane != 0 ? block.ChromaMode : block.IsSplit ? block.GetMode( y * 2 + x ) : block.Mode;
						_intra.Predict( mode, pixels, position, stride, 4 << transform, y > 0 || _hasAbove, x > 0 || _hasLeft, x + step < width,
							((_frame.Columns - _column) * unit - x) * 4, ((_frame.Rows - _row) * unit - y) * 4 );
						if ( block.IsSkipped )
							continue;
						kind = plane != 0 || transform == LargestTransform || _parameters.IsLossless ? 0 : Vp9Tables.TransformKinds[(int)mode];
					}

					int count = ReadCoefficients( block, plane, transform, kind, _column * unit + x, _row * unit + y );
					if ( count == 0 )
						continue;

					hasCoefficients = true;
					AddTransform( pixels, position, stride, transform, kind, count );
				}
			}
		}

		return hasCoefficients;
	}

	private void AddTransform( byte[] pixels, int position, int stride, int transform, int kind, int count )
	{
		int[] coefficients = _coefficients;
		int size = 4 << transform;
		int rows = (_usedPositions >> transform + 2) + 1;
		if ( _parameters.IsLossless )
			_transform.AddLossless( coefficients, pixels, position, stride );
		else if ( count == 1 && kind == 0 )
			_transform.AddFlat( coefficients[0], transform, pixels, position, stride );
		else
			_transform.Add( coefficients, transform, kind, rows, pixels, position, stride );
		Array.Clear( coefficients, 0, rows * size );
	}

	private void PredictInter( in Vp9Block block )
	{
		PredictFrom( block, false );
		if ( block.IsCompound )
			PredictFrom( block, true );
	}

	private void PredictFrom( in Vp9Block block, bool isSecond )
	{
		Vp9Reference reference = _frame.GetReference( isSecond ? block.SecondReference : block.FirstReference );
		for ( int plane = 0; plane < Vp9Picture.PlaneCount; plane++ )
		{
			int size = plane == 0 ? 8 : 4;
			if ( !block.IsSplit )
			{
				PredictArea( block, reference, plane, 0, 0, _width * size, _height * size, isSecond ? block.Second : block.First, isSecond );
				continue;
			}

			ReadOnlySpan<Vp9Vector> vectors = _frame.SplitVectors.AsSpan( _cell * Vp9Frame.SplitVectorCount, Vp9Frame.SplitVectorCount );
			int offset = isSecond ? 1 : 0;
			if ( plane != 0 )
			{
				int row = vectors[offset].Row + vectors[offset + 2].Row + vectors[offset + 4].Row + vectors[offset + 6].Row;
				int column = vectors[offset].Column + vectors[offset + 2].Column + vectors[offset + 4].Column + vectors[offset + 6].Column;
				PredictArea( block, reference, plane, 0, 0, 4, 4, new Vp9Vector( DivideByFour( row ), DivideByFour( column ) ), isSecond );
				continue;
			}

			for ( int part = 0; part < 4; part++ )
				PredictArea( block, reference, plane, (part & 1) * 4, (part >> 1) * 4, 4, 4, vectors[part * 2 + offset], isSecond );
		}
	}

	private static short DivideByFour( int sum ) => (short)((sum < 0 ? sum - 2 : sum + 2) / 4);

	private void PredictArea( in Vp9Block block, Vp9Reference reference, int plane, int x, int y, int width, int height, Vp9Vector vector, bool isSecond )
	{
		int size = plane == 0 ? 8 : 4;
		int scale = plane == 0 ? 2 : 1;
		int left = _column * size + x;
		int top = _row * size + y;
		VideoPlane pixels = _frame.Target.Planes[plane];
		Vp9Area target = new( pixels.Pixels, top * pixels.Stride + left, pixels.Stride, width, height, isSecond );
		VideoPlane source = reference.Picture.Planes[plane];
		if ( !reference.IsScaled )
		{
			_inter.Predict( source, left, top, new Vp9Vector( (short)(vector.Row * scale), (short)(vector.Column * scale) ), block.Filter, target );
			return;
		}

		int row = LimitScaled( vector.Row * scale, _row, _height, _frame.Rows, size );
		int column = LimitScaled( vector.Column * scale, _column, _width, _frame.Columns, size );
		row = reference.ScaleRow( row ) + (reference.ScaleRow( _row * 8 + y << Vp9Reference.PositionBits ) & Vp9Reference.PositionMask);
		column = reference.ScaleColumn( column ) + (reference.ScaleColumn( _column * 8 + x << Vp9Reference.PositionBits ) & Vp9Reference.PositionMask);
		top = reference.ScaleRow( top ) + (row >> Vp9Reference.PositionBits);
		left = reference.ScaleColumn( left ) + (column >> Vp9Reference.PositionBits);
		Vp9Vector phase = new( (short)(row & Vp9Reference.PositionMask), (short)(column & Vp9Reference.PositionMask) );
		_inter.PredictScaled( source, left, top, phase, reference.Step, block.Filter, target );
	}

	private static int LimitScaled( int distance, int cell, int extent, int cells, int size )
	{
		int margin = extent * size + 4 << Vp9Reference.PositionBits;
		int unit = size << Vp9Reference.PositionBits;
		return Math.Clamp( distance, -cell * unit - margin, (cells - extent - cell) * unit + margin - Vp9Reference.WholeStep );
	}
}
