using System.IO;

namespace Emulotl.Switch;

public sealed partial class SliceDecoder
{
	private const int RawType = 25;
	private const int RawPattern = 0x2F;
	private const int FullLumaPattern = 15;
	private const int QuantizerCount = 52;
	private const int ChromaBlocks = 256;
	private const int ChromaPlaneSize = 64;

	private static readonly byte[] BlockX = [0, 1, 0, 1, 2, 3, 2, 3, 0, 1, 0, 1, 2, 3, 2, 3];
	private static readonly byte[] BlockY = [0, 0, 1, 1, 0, 0, 1, 1, 2, 2, 3, 3, 2, 2, 3, 3];
	private static readonly byte[] BlockOrder = [0, 1, 4, 5, 2, 3, 6, 7, 8, 9, 12, 13, 10, 11, 14, 15];

	private readonly BitReader _reader = new();
	private readonly CabacDecoder _cabac = new();
	private readonly SliceHeader _header = new();
	private readonly IntraPredictor _intra = new();
	private readonly InterPredictor _inter = new();
	private readonly Dequantizer _dequantizer = new();
	private readonly int[] _coefficients = new int[ChromaBlocks + ChromaPlaneSize * 2];
	private readonly int[] _constants = new int[16];

	private PictureParameters _parameters;
	private VideoPicture _target;
	private MacroblockGrid _grid;
	private int _sliceNumber;
	private int _macroblock;
	private int _column;
	private int _line;
	private int _left;
	private int _top;
	private int _topRight;
	private int _topLeft;
	private int _quantizer;
	private bool _hadQuantizerChange;
	private int _chromaQuantizer1;
	private int _chromaQuantizer2;
	private IntraEdges _intraEdges;

	private bool IsForward => _header.Kind == SliceKind.Forward;

	public void Begin( PictureParameters parameters, VideoPicture target, MacroblockGrid grid )
	{
		_parameters = parameters;
		_target = target;
		_grid = grid;
		_sliceNumber = -1;
		_dequantizer.Prepare( parameters );
		Array.Clear( _coefficients );
	}

	public void Decode( ReadOnlySpan<byte> unit )
	{
		_sliceNumber++;
		_reader.Load( unit );
		_header.Read( _reader, _parameters );
		SetQuantizer( Math.Clamp( _header.Quantizer, 0, QuantizerCount - 1 ) );
		_hadQuantizerChange = false;
		_macroblock = _header.FirstMacroblock;
		if ( _header.Kind == SliceKind.Bidirectional )
			PrepareBidirectional();

		if ( _parameters.IsCabac )
			DecodeCabacSlice();
		else
			DecodeCavlcSlice();
	}

	private void DecodeCabacSlice()
	{
		_reader.Position = _reader.Position + 7 & ~7;
		_cabac.Begin( _reader.Data, _reader.Position );
		_cabac.ResetContexts( _header.ContextSet, _quantizer );
		do
		{
			BeginMacroblock();
			if ( _header.Kind != SliceKind.Intra && ReadSkipFlag() )
				DecodeSkipped();
			else
				DecodeMacroblock();
			_macroblock++;
		}
		while ( !_cabac.DecodeEnd() );
	}

	private void DecodeCavlcSlice()
	{
		while ( true )
		{
			if ( _header.Kind != SliceKind.Intra )
			{
				for ( int skipped = _reader.ReadUnsigned(); skipped > 0; skipped-- )
				{
					BeginMacroblock();
					DecodeSkipped();
					_macroblock++;
				}

				if ( !_reader.HasMore )
					return;
			}

			BeginMacroblock();
			DecodeMacroblock();
			_macroblock++;
			if ( !_reader.HasMore )
				return;
		}
	}

	private void BeginMacroblock()
	{
		if ( _macroblock >= _grid.Slices.Length || _grid.Slices[_macroblock] >= 0 )
			throw new InvalidDataException( "The slice leaves its picture" );

		int width = _grid.Width;
		_column = _macroblock % width;
		_line = _macroblock / width;
		_grid.Slices[_macroblock] = _sliceNumber;
		_grid.DeblockingModes[_macroblock] = (byte)_header.DeblockingMode;
		_grid.AlphaOffsets[_macroblock] = (sbyte)_header.AlphaOffset;
		_grid.BetaOffsets[_macroblock] = (sbyte)_header.BetaOffset;
		_left = _column > 0 ? FindInSlice( _macroblock - 1 ) : -1;
		_top = FindInSlice( _macroblock - width );
		_topRight = _column < width - 1 ? FindInSlice( _macroblock - width + 1 ) : -1;
		_topLeft = _column > 0 ? FindInSlice( _macroblock - width - 1 ) : -1;
	}

	private int FindInSlice( int macroblock ) => macroblock >= 0 && _grid.Slices[macroblock] == _sliceNumber ? macroblock : -1;

	private void SetQuantizer( int quantizer )
	{
		_quantizer = quantizer;
		_chromaQuantizer1 = Dequantizer.GetChroma( quantizer + _parameters.FirstChromaOffset );
		_chromaQuantizer2 = Dequantizer.GetChroma( quantizer + _parameters.SecondChromaOffset );
	}

	private void DecodeSkipped()
	{
		_grid.Quantizers[_macroblock] = (byte)_quantizer;
		_hadQuantizerChange = false;
		if ( IsForward )
		{
			_grid.Kinds[_macroblock] = MacroblockKind.Skipped;
			PredictSkipped();
		}
		else
		{
			_grid.Kinds[_macroblock] = MacroblockKind.Skipped | MacroblockKind.Direct;
			DeriveDirect( FullLumaPattern );
		}

		CompensateMotion();
	}

	private void DecodeMacroblock()
	{
		int firstIntra = _header.Kind switch
		{
			SliceKind.Intra => 0,
			SliceKind.Forward => 5,
			_ => 23,
		};
		int type = ReadMacroblockType();
		if ( type >= firstIntra )
			DecodeIntra( type - firstIntra );
		else
			DecodeInter( type );
	}

	private void DecodeIntra( int type )
	{
		if ( type > RawType )
			throw new InvalidDataException( "Invalid macroblock type" );
		if ( type == RawType )
		{
			ReadRaw();
			return;
		}

		_intraEdges = (IsUsableForIntra( _left ) ? IntraEdges.Left : IntraEdges.None)
			| (IsUsableForIntra( _top ) ? IntraEdges.Top : IntraEdges.None)
			| (IsUsableForIntra( _topRight ) ? IntraEdges.TopRight : IntraEdges.None)
			| (IsUsableForIntra( _topLeft ) ? IntraEdges.TopLeft : IntraEdges.None);

		bool isWhole = type > 0;
		bool isLarge = false;
		_grid.Kinds[_macroblock] = isWhole ? MacroblockKind.IntraLarge : MacroblockKind.IntraSmall;
		if ( !isWhole )
		{
			isLarge = _parameters.AllowsLargeTransform && ReadTransformFlag();
			if ( isLarge )
				_grid.Kinds[_macroblock] |= MacroblockKind.LargeTransform;
			ReadIntraModes( isLarge );
		}

		int chromaMode = _parameters.HasChroma ? ReadChromaMode() : 0;
		if ( chromaMode > 3 )
			throw new InvalidDataException( "Invalid intra prediction" );
		_grid.ChromaModes[_macroblock] = (byte)chromaMode;

		int pattern = isWhole ? ((type - 1) / 4 % 3 << 4) | (type > 12 ? FullLumaPattern : 0) : ReadPattern( true );
		ReadResidual( pattern, true, isWhole, isLarge );

		if ( isWhole )
		{
			IntraPredictor.PredictLuma( _target.Planes[0], LumaOffset, _target.Width, type - 1 & 3, _intraEdges );
			AddLuma( false );
		}
		else
		{
			ReconstructIntraBlocks( isLarge );
		}

		if ( !_parameters.HasChroma )
			return;

		for ( int plane = 1; plane < 3; plane++ )
			IntraPredictor.PredictChroma( _target.Planes[plane], ChromaOffset, _target.Width / 2, chromaMode, _intraEdges );
		AddChroma( pattern );
	}

	private int LumaOffset => (_line * _target.Width + _column) * 16;
	private int ChromaOffset => (_line * (_target.Width / 2) + _column) * 8;

	private bool IsUsableForIntra( int macroblock )
		=> macroblock >= 0 && (!_parameters.IsIntraConstrained || (_grid.Kinds[macroblock] & MacroblockKind.Intra) != 0);

	private void ReadRaw()
	{
		int position = _parameters.IsCabac ? _cabac.Position : _reader.Position;
		position = position + 7 & ~7;
		_reader.Position = position;
		for ( int plane = 0; plane < (_parameters.HasChroma ? 3 : 1); plane++ )
		{
			int size = plane == 0 ? 16 : 8;
			int stride = plane == 0 ? _target.Width : _target.Width / 2;
			int offset = plane == 0 ? LumaOffset : ChromaOffset;
			for ( int y = 0; y < size; y++ )
			{
				for ( int x = 0; x < size; x++ )
					_target.Planes[plane][offset + y * stride + x] = (byte)_reader.Read( 8 );
			}
		}

		if ( _parameters.IsCabac )
			_cabac.Begin( _reader.Data, _reader.Position );

		_grid.Kinds[_macroblock] = MacroblockKind.IntraRaw;
		_grid.Patterns[_macroblock] = RawPattern;
		_grid.Quantizers[_macroblock] = 0;
		_grid.ConstantFlags[_macroblock] = 7;
		_grid.Counts.AsSpan( _macroblock * MacroblockGrid.CountsPerMacroblock, MacroblockGrid.CountsPerMacroblock ).Fill( 16 );
		_hadQuantizerChange = false;
	}

	private void ReadIntraModes( bool isLarge )
	{
		int step = isLarge ? 4 : 1;
		for ( int block = 0; block < 16; block += step )
		{
			int x = BlockX[block];
			int y = BlockY[block];
			int predicted = Math.Min( GetIntraMode( x - 1, y ), GetIntraMode( x, y - 1 ) );
			if ( predicted < 0 )
				predicted = MacroblockGrid.DefaultMode;

			int read = ReadIntraMode();
			sbyte mode = (sbyte)(read < 0 ? predicted : read < predicted ? read : read + 1);
			int start = _macroblock * 16 + y * 4 + x;
			_grid.Modes[start] = mode;
			if ( isLarge )
				_grid.Modes[start + 1] = _grid.Modes[start + 4] = _grid.Modes[start + 5] = mode;
		}
	}

	private int GetIntraMode( int x, int y )
	{
		int macroblock = x < 0 ? _left : y < 0 ? _top : _macroblock;
		if ( macroblock != _macroblock && !IsUsableForIntra( macroblock ) )
			return -1;
		return _grid.Modes[macroblock * 16 + (y & 3) * 4 + (x & 3)];
	}

	private void ReconstructIntraBlocks( bool isLarge )
	{
		int size = isLarge ? 8 : 4;
		int step = isLarge ? 4 : 1;
		int coded = _grid.CodedBlocks[_macroblock];
		for ( int block = 0; block < 16; block += step )
		{
			int x = BlockX[block];
			int y = BlockY[block];
			int offset = LumaOffset + (y * _target.Width + x) * 4;
			_intra.PredictBlock( _target.Planes[0], offset, _target.Width, size, _grid.Modes[_macroblock * 16 + y * 4 + x], GetBlockEdges( x, y, size / 4 ) );
			if ( (coded >> y * 4 + x & 1) == 0 )
				continue;

			Span<byte> target = _target.Planes[0].AsSpan( offset );
			if ( isLarge )
				InverseTransform.AddLarge( _coefficients.AsSpan( block * 16, 64 ), target, _target.Width );
			else
				InverseTransform.AddSmall( _coefficients.AsSpan( block * 16, 16 ), target, _target.Width );
		}
	}

	private IntraEdges GetBlockEdges( int x, int y, int width )
	{
		IntraEdges edges = IntraEdges.None;
		if ( x > 0 || (_intraEdges & IntraEdges.Left) != 0 )
			edges |= IntraEdges.Left;
		if ( y > 0 || (_intraEdges & IntraEdges.Top) != 0 )
			edges |= IntraEdges.Top;
		if ( x > 0 && y > 0 || (_intraEdges & (x > 0 ? IntraEdges.Top : y > 0 ? IntraEdges.Left : IntraEdges.TopLeft)) != 0 )
			edges |= IntraEdges.TopLeft;

		int right = x + width;
		bool hasTopRight = y == 0
			? (_intraEdges & (right < 4 ? IntraEdges.Top : IntraEdges.TopRight)) != 0
			: right < 4 && BlockOrder[(y - 1) * 4 + right] < BlockOrder[y * 4 + x];
		return hasTopRight ? edges | IntraEdges.TopRight : edges;
	}

	private void AddLuma( bool isLarge )
	{
		int coded = _grid.CodedBlocks[_macroblock];
		if ( coded == 0 )
			return;

		for ( int block = 0; block < 16; block += isLarge ? 4 : 1 )
		{
			int x = BlockX[block];
			int y = BlockY[block];
			if ( (coded >> y * 4 + x & 1) == 0 )
				continue;

			Span<byte> target = _target.Planes[0].AsSpan( LumaOffset + (y * _target.Width + x) * 4 );
			if ( isLarge )
				InverseTransform.AddLarge( _coefficients.AsSpan( block * 16, 64 ), target, _target.Width );
			else
				InverseTransform.AddSmall( _coefficients.AsSpan( block * 16, 16 ), target, _target.Width );
		}
	}

	private void AddChroma( int pattern )
	{
		if ( pattern >> 4 == 0 )
			return;

		int stride = _target.Width / 2;
		for ( int plane = 0; plane < 2; plane++ )
		{
			for ( int block = 0; block < 4; block++ )
			{
				int offset = ChromaOffset + (block >> 1) * 4 * stride + (block & 1) * 4;
				InverseTransform.AddSmall( _coefficients.AsSpan( ChromaBlocks + plane * ChromaPlaneSize + block * 16, 16 ), _target.Planes[plane + 1].AsSpan( offset ), stride );
			}
		}
	}
}
