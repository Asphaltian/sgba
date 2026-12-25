using System.Numerics;

namespace Emulotl.Switch;

public sealed class Vp9LoopFilter
{
	private const int CellSize = 8;
	private const int LargestLevel = 63;
	private const int MaskCount = 18;
	private const int LumaLeft = 0;
	private const int LumaAbove = 4;
	private const int LumaInner = 8;
	private const int ChromaLeft = 9;
	private const int ChromaAbove = 13;
	private const int ChromaInner = 17;
	private const int KindCount = 3;
	private const int Narrow = 0;
	private const int Middle = 1;
	private const int Wide = 2;
	private const int Whole = 3;

	private const ulong LumaColumns = 0x0101010101010101;
	private const ulong ChromaColumns = 0x1111;

	private static ReadOnlySpan<ulong> LumaLeftEdges => [ulong.MaxValue, ulong.MaxValue, 0x5555555555555555, 0x1111111111111111];
	private static ReadOnlySpan<ulong> LumaAboveEdges => [ulong.MaxValue, ulong.MaxValue, 0x00FF00FF00FF00FF, 0x000000FF000000FF];
	private static ReadOnlySpan<ulong> ChromaLeftEdges => [0xFFFF, 0xFFFF, 0x5555, 0x1111];
	private static ReadOnlySpan<ulong> ChromaAboveEdges => [0xFFFF, 0xFFFF, 0x0F0F, 0x000F];

	private readonly byte[] _levels = new byte[Vp9Parameters.SegmentCount * (Vp9Parameters.ReferenceCount + 1) * 2];
	private readonly byte[] _insideLimits = new byte[LargestLevel + 1];
	private ulong[] _masks = [];
	private byte[] _cellLevels = [];
	private int _columns;
	private int _rows;
	private int _superColumns;

	public bool IsActive { get; private set; }

	public void Begin( Vp9Parameters parameters, int columns, int rows )
	{
		IsActive = parameters.FilterLevel != 0;
		if ( !IsActive )
			return;

		_columns = columns;
		_rows = rows;
		_superColumns = columns + 7 >> 3;
		int superBlocks = _superColumns * (rows + 7 >> 3);
		if ( _masks.Length < superBlocks * MaskCount )
		{
			_masks = new ulong[superBlocks * MaskCount];
			_cellLevels = new byte[superBlocks * 64];
		}

		Array.Clear( _masks, 0, superBlocks * MaskCount );
		SetLimits( parameters.Sharpness );
		SetLevels( parameters );
	}

	private void SetLimits( int sharpness )
	{
		int shift = sharpness switch
		{
			0 => 0,
			<= 4 => 1,
			_ => 2,
		};
		int largest = sharpness == 0 ? LargestLevel : 9 - sharpness;
		for ( int level = 0; level < _insideLimits.Length; level++ )
			_insideLimits[level] = (byte)Math.Max( Math.Min( level >> shift, largest ), 1 );
	}

	private void SetLevels( Vp9Parameters parameters )
	{
		int scale = 1 << (parameters.FilterLevel >> 5);
		for ( int segment = 0; segment < Vp9Parameters.SegmentCount; segment++ )
		{
			int level = parameters.FilterLevel;
			if ( parameters.HasFeature( segment, Vp9SegmentFeatures.FilterLevel ) )
				level = Math.Clamp( parameters.GetFeature( segment, 1 ) + (parameters.HasAbsoluteSegments ? 0 : level), 0, LargestLevel );

			for ( int reference = 0; reference <= Vp9Parameters.ReferenceCount; reference++ )
			{
				for ( int mode = 0; mode < 2; mode++ )
				{
					int change = parameters.HasFilterDeltas ? parameters.GetReferenceDelta( reference ) + (reference == 0 ? 0 : parameters.GetModeDelta( mode )) : 0;
					_levels[GetLevelIndex( segment, reference, mode )] = (byte)Math.Clamp( level + change * scale, 0, LargestLevel );
				}
			}
		}
	}

	private static int GetLevelIndex( int segment, int reference, int mode ) => (segment * (Vp9Parameters.ReferenceCount + 1) + reference) * 2 + mode;

	public void AddBlock( in Vp9Block block, int row, int column, int width, int height )
	{
		byte level = _levels[GetLevelIndex( block.Segment, block.FirstReference, block.Mode is Vp9Mode.Nearest or Vp9Mode.Near or Vp9Mode.New ? 1 : 0 )];
		if ( level == 0 )
			return;

		int superBlock = (row >> 3) * _superColumns + (column >> 3);
		int shift = (row & 7) * 8 + (column & 7);
		for ( int y = 0; y < height; y++ )
			_cellLevels.AsSpan( superBlock * 64 + shift + y * 8, width ).Fill( level );

		bool hasInner = !block.IsSkipped || !block.IsInter;
		Span<ulong> masks = _masks.AsSpan( superBlock * MaskCount, MaskCount );
		ulong top = (1UL << width) - 1;
		ulong left = LumaColumns >> (8 - height) * 8;
		AddEdges( masks, LumaLeft, block.Transform, left, top * left, LumaLeftEdges, shift, hasInner );
		AddEdges( masks, LumaAbove, block.Transform, top, top * left, LumaAboveEdges, shift, hasInner );
		if ( hasInner && block.Transform == 0 )
			masks[LumaInner] |= top * left << shift;

		if ( ((row | column) & 1) != 0 )
			return;

		int transform = Math.Min( block.Transform, Vp9Tables.LargestChromaTransforms[block.Size] );
		shift = (row & 7) * 2 + ((column & 7) >> 1);
		top = (1UL << (width + 1 >> 1)) - 1;
		left = ChromaColumns >> (4 - (height + 1 >> 1)) * 4;
		AddEdges( masks, ChromaLeft, transform, left, top * left, ChromaLeftEdges, shift, hasInner );
		AddEdges( masks, ChromaAbove, transform, top, top * left, ChromaAboveEdges, shift, hasInner );
		if ( hasInner && transform == 0 )
			masks[ChromaInner] |= top * left << shift;
	}

	private static void AddEdges( Span<ulong> masks, int first, int transform, ulong border, ulong area, ReadOnlySpan<ulong> edges, int shift, bool hasInner )
		=> masks[first + transform] |= (hasInner ? border | area & edges[transform] : border) << shift;

	public void Filter( Vp9Picture picture, int superRow, int superColumn )
	{
		int superBlock = superRow * _superColumns + superColumn;
		Span<ulong> masks = _masks.AsSpan( superBlock * MaskCount, MaskCount );
		int rows = Math.Min( _rows - superRow * 8, 8 );
		int columns = Math.Min( _columns - superColumn * 8, 8 );
		LimitMasks( masks, rows, columns, superRow == 0, superColumn == 0 );

		ReadOnlySpan<byte> levels = _cellLevels.AsSpan( superBlock * 64, 64 );
		VideoPlane luma = picture.Planes[0];
		int stride = luma.Stride;
		int start = (superRow * stride + superColumn) * 64;
		FilterEdges( luma.Pixels, start, 1, stride, masks[LumaLeft..], masks[LumaInner], levels, 8, 1 );
		FilterEdges( luma.Pixels, start, stride, 1, masks[LumaAbove..], masks[LumaInner], levels, 8, 1 );

		stride = picture.Planes[1].Stride;
		start = (superRow * stride + superColumn) * 32;
		ulong aboveInner = masks[ChromaInner];
		if ( (rows & 1) != 0 )
			aboveInner &= (1UL << (rows >> 1) * 4) - 1;
		for ( int plane = 1; plane < Vp9Picture.PlaneCount; plane++ )
		{
			FilterEdges( picture.Planes[plane].Pixels, start, 1, stride, masks[ChromaLeft..], masks[ChromaInner], levels, 4, 2 );
			FilterEdges( picture.Planes[plane].Pixels, start, stride, 1, masks[ChromaAbove..], aboveInner, levels, 4, 2 );
		}
	}

	private static void LimitMasks( Span<ulong> masks, int rows, int columns, bool isFirstRow, bool isFirstColumn )
	{
		JoinSizes( masks[LumaLeft..], LumaLeftEdges[Whole] );
		JoinSizes( masks[LumaAbove..], LumaAboveEdges[Whole] );
		JoinSizes( masks[ChromaLeft..], ChromaLeftEdges[Whole] );
		JoinSizes( masks[ChromaAbove..], ChromaAboveEdges[Whole] );

		int chromaRows = rows + 1 >> 1;
		int chromaColumns = columns + 1 >> 1;
		ulong luma = ((1UL << columns) - 1) * (LumaColumns >> (8 - rows) * 8);
		ulong chroma = ((1UL << chromaColumns) - 1) * (ChromaColumns >> (4 - chromaRows) * 4);
		ulong chromaInner = columns == 8 ? chroma : ((1UL << (columns >> 1)) - 1) * ChromaColumns & chroma;
		masks[LumaInner] &= luma;
		masks[ChromaInner] &= chromaInner;
		for ( int kind = 0; kind < KindCount; kind++ )
		{
			masks[LumaLeft + kind] &= isFirstColumn ? luma & ~LumaColumns : luma;
			masks[LumaAbove + kind] &= isFirstRow ? luma & ~0xFFUL : luma;
			masks[ChromaLeft + kind] &= isFirstColumn ? chroma & ~ChromaColumns : chroma;
			masks[ChromaAbove + kind] &= isFirstRow ? chroma & ~0xFUL : chroma;
		}

		if ( rows is 1 or 5 )
			Shorten( masks[ChromaAbove..], 0xFUL << (rows >> 1) * 4 );
		if ( columns is 1 or 5 )
			Shorten( masks[ChromaLeft..], ChromaColumns << (columns >> 1) );
	}

	private static void JoinSizes( Span<ulong> masks, ulong borders )
	{
		masks[Wide] |= masks[Whole];
		masks[Middle] |= masks[Narrow] & borders;
		masks[Narrow] &= ~borders;
	}

	private static void Shorten( Span<ulong> masks, ulong area )
	{
		masks[Middle] |= masks[Wide] & area;
		masks[Wide] &= ~area;
	}

	private void FilterEdges( byte[] plane, int start, int across, int along, ReadOnlySpan<ulong> masks, ulong inner, ReadOnlySpan<byte> levels, int width, int spacing )
	{
		int stride = Math.Max( across, along );
		int widthBits = BitOperations.Log2( (uint)width );
		ulong wide = masks[Wide];
		ulong middle = masks[Middle];
		ulong narrow = masks[Narrow];
		for ( ulong pending = wide | middle | narrow | inner; pending != 0; pending &= pending - 1 )
		{
			int cell = BitOperations.TrailingZeroCount( pending );
			ulong bit = 1UL << cell;
			int row = cell >> widthBits;
			int column = cell & width - 1;
			int level = levels[(row * 8 + column) * spacing];
			int position = start + (row * stride + column) * CellSize;
			int inside = _insideLimits[level];
			int edge = 2 * (level + 2) + inside;
			int steep = level >> 4;
			if ( (wide & bit) != 0 )
				Vp9Edge.FilterWide( plane, position, across, along, edge, inside, steep );
			else if ( (middle & bit) != 0 )
				Vp9Edge.FilterMiddle( plane, position, across, along, edge, inside, steep );
			else if ( (narrow & bit) != 0 )
				Vp9Edge.FilterNarrow( plane, position, across, along, edge, inside, steep );
			if ( (inner & bit) != 0 )
				Vp9Edge.FilterNarrow( plane, position + across * 4, across, along, edge, inside, steep );
		}
	}
}
