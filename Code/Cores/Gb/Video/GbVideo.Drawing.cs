namespace Emulotl.Gb;

public sealed partial class GbVideo
{
	private const byte LineStart = 0xF0;
	private const byte ScrolledStart = 0xF8;
	private const byte BeforeStart = LineStart - 1;
	private const byte BeforeScrolled = ScrolledStart - 1;
	private const byte NoWindowLine = 0xFF;
	private const int WindowDesyncColumn = 166;
	private const int LongestDrawing = 300;
	private const int ShortestDrawing = 167;

	private readonly PixelQueue _background = new();
	private readonly PixelQueue _objects = new();
	private byte _position;
	private int _column;
	private byte _windowLine;
	private bool _isWindowLineReached;
	private bool _isWindowCheckDue;
	private bool _hasJustCheckedWindow;
	private bool _isWindowActive;
	private bool _isWindowStarting;
	private bool _isWindowPixelCanceled;
	private bool _hasWindowDesync;
	private bool _insertsPixel;
	private bool _isScrolledFinely;
	private int _windowCheckPhase;

	private int FineScroll => gb.Io[Register.SCX] & 7;
	private byte WindowColumn => gb.Io[Register.WX];

	public void CancelWindowPixel() => _isWindowPixelCanceled |= _isWindowStarting;

	private void ResetDrawing()
	{
		_background.Clear();
		_objects.Clear();
		_position = _windowLine = 0;
		_column = _windowCheckPhase = _batchLength = 0;
		_isWindowLineReached = _isWindowCheckDue = _hasJustCheckedWindow = false;
		_isWindowActive = _isWindowStarting = _isWindowPixelCanceled = _hasWindowDesync = false;
		_insertsPixel = _isScrolledFinely = false;
		ResetFetcher();
	}

	private void StartDrawing()
	{
		_isWindowPixelCanceled = false;
		_background.Clear();
		_objects.Clear();
		_background.PushTile( 0, 0, 0 );
		_column = 0;
		_fetchStep = FetchStep.Tile;
		_batchLength = PredictLength();
		_stage = _batchLength != 0 ? Stage.DrawBatch : Stage.Draw;
	}

	private int PredictLength()
	{
		if ( _position != LineStart || gb.Dma.IsBlockActive || gb.Cpu.IsStopped || gb.Dma.IsActive || _isWindowActive )
			return 0;

		bool hasWindow = _isWindowLineReached && Has( Lcdc.Window );
		if ( hasWindow && WindowColumn is < 7 or WindowDesyncColumn or WindowDesyncColumn + 1 )
			return 0;
		if ( _isWindowLineReached && !hasWindow && WindowColumn <= WindowDesyncColumn && !gb.IsColor )
			return 0;
		if ( _objectCount == 0 && !hasWindow )
			return ShortestDrawing + FineScroll;
		if ( gb.Dma.WaitsForHBlank )
			return 0;

		bool canInterrupt = (gb.Io[Register.STAT] & 8) != 0 && (gb.InterruptEnable & Interrupt.Stat) != 0;
		return canInterrupt ? 0 : LongestDrawing;
	}

	private void RunDrawing()
	{
		switch ( _stage )
		{
			case Stage.DrawBatch:
				DrawAtOnce();
				break;
			case Stage.Draw:
				Draw();
				break;
			case Stage.DrawWindow:
				ActivateWindow();
				DrawObjects();
				break;
			case Stage.Pixel:
				if ( _hasWindowDesync )
				{
					_interruptMode = Mode.HBlank;
					UpdateStat();
				}

				Draw();
				break;
			default:
				RunObjectFetch();
				break;
		}
	}

	private void DrawAtOnce()
	{
		if ( _cycles / 2 < _batchLength )
		{
			_stage = Stage.Draw;
			return;
		}

		_column = _position = Width;
		_lineCycles += _batchLength;
		DrawLine();
		Sleep( Stage.DrawEnd, _batchLength );
	}

	private void Draw()
	{
		_hasWindowDesync = false;
		if ( _hasJustCheckedWindow )
			_hasJustCheckedWindow = false;
		else if ( !_isWindowActive && _isWindowLineReached && Has( Lcdc.Window ) && StartWindow() )
			return;
		DrawObjects();
	}

	private bool StartWindow()
	{
		if ( !IsWindowReached() )
		{
			if ( !gb.IsColor && WindowColumn == WindowDesyncColumn && WindowColumn == (byte)(_position + 7) )
				_windowLine++;
			return false;
		}

		_windowLine++;
		_windowTile = 0;
		_background.Clear();
		if ( WindowColumn == 0 && FineScroll != 0 && !gb.IsColor )
		{
			_lineCycles++;
			Sleep( Stage.DrawWindow, 1 );
			return true;
		}

		_hasWindowDesync = WindowColumn == WindowDesyncColumn;
		ActivateWindow();
		return false;
	}

	private bool IsWindowReached()
	{
		if ( WindowColumn == 0 )
			return _position == LineStart ? FineScroll != 0 : _position is > LineStart and <= ScrolledStart + 1;
		if ( WindowColumn >= WindowDesyncColumn + (gb.IsColor ? 1 : 0) )
			return false;
		if ( WindowColumn == (byte)(_position + 7) )
			return true;
		if ( gb.IsColor || WindowColumn != (byte)(_position + 6) || HasWindowJustMoved )
			return false;

		_column = Math.Max( _column - 1, 0 );
		return true;
	}

	private void ActivateWindow()
	{
		_isWindowActive = true;
		_fetchStep = FetchStep.Tile;
		_isWindowStarting = true;
	}

	private void DrawObjects()
	{
		bool isAtWindow = WindowColumn == (byte)(_position + 7) && (!gb.IsColor || WindowColumn == 0);
		if ( isAtWindow && _isWindowActive && !_isWindowStarting && _fetchStep == FetchStep.Tile && _background.Count == PixelQueue.Length )
			_insertsPixel = true;

		while ( _objectCount != 0 && _objectX[_objectCount - 1] < ObjectPosition )
			_objectCount--;
		_isFetchingObject = true;
		FetchObjects();
	}

	private void FinishPixel()
	{
		_isObjectFetchAborted = _isFetchingObject = false;
		DrawPixel();
		AdvanceFetcher();
		if ( _position == Width )
		{
			FinishDrawing();
			return;
		}

		_lineCycles++;
		Sleep( Stage.Pixel, 1 );
	}

	private void DrawPixel()
	{
		bool isObjectPending = _objectCount != 0 && (Has( Lcdc.Objects ) || gb.IsColor) && _objectX[_objectCount - 1] == 0;
		if ( isObjectPending || _background.Count == 0 )
			return;

		int background = _insertsPixel ? 0 : _background.Pop();
		_insertsPixel = false;
		int pixel = _objects.Count != 0 ? _objects.Pop() : 0;
		if ( (byte)(_position + 16) < 8 && !Scroll() )
			return;

		_isWindowStarting = false;
		if ( _position < Width )
			Screen.Pixels[_line * Width + _column++] = _isPaletteHidden ? (ushort)0 : Mix( background, Has( Lcdc.Objects ) ? pixel : 0 );
		_position++;
	}

	private bool Scroll()
	{
		if ( _position == BeforeStart )
		{
			_position = LineStart;
		}
		else if ( (_position & 7) == FineScroll || _isWindowStarting && (_position & 7) == 6 && FineScroll == 7 )
		{
			_position = ScrolledStart;
		}
		else if ( _position == BeforeScrolled )
		{
			_position = LineStart;
			return false;
		}
		else
		{
			_isScrolledFinely = true;
		}

		return true;
	}

	private ushort Mix( int background, int pixel )
	{
		bool isBehind = ((background | pixel) & PixelQueue.BehindBackground) != 0;
		if ( !Has( Lcdc.Background ) )
		{
			isBehind = false;
			if ( !gb.IsColorMode )
				background &= ~PixelQueue.ColorMask;
		}

		int color = pixel & PixelQueue.ColorMask;
		bool isObject = color != 0 && !(isBehind && (background & PixelQueue.ColorMask) != 0);
		return isObject ? ObjectColor( color, PixelQueue.PaletteOf( pixel ) ) : BackgroundColor( background & PixelQueue.ColorMask, PixelQueue.PaletteOf( background ) );
	}

	private void FinishDrawing()
	{
		_position = LineStart;
		_isScrolledFinely = false;
		if ( _fetchStep is FetchStep.High or FetchStep.HighEnd )
			_tileHigh = _tileLow;
		Screen.RepeatLast( _line, _column, BackgroundColor( 0, 0 ) );
		_column = Width;

		if ( _line == Height - 1 )
			_windowLine = NoWindowLine;
		_isWindowActive = !gb.IsColor && _isWindowLineReached && Has( Lcdc.Window ) && WindowColumn == WindowDesyncColumn;
		if ( _isWindowActive )
		{
			_windowTile = 1;
			_windowLine++;
		}

		if ( !gb.IsDoubleSpeed )
		{
			CurrentMode = _interruptMode = Mode.HBlank;
			SetMemoryBlocked( false );
			_isOamReadBlocked = gb.IsColor;
		}

		_lineCycles++;
		Sleep( Stage.HBlank, 1 );
	}
}
