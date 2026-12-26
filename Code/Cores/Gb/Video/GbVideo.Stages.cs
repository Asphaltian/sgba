namespace Emulotl.Gb;

public sealed partial class GbVideo
{
	private const int FirstDesyncedPosition = 156;

	private enum Stage
	{
		PowerOn,
		LcdOff,
		FirstLine,
		FirstLineBlocked,
		FirstLineDraw,
		FirstLinePalettes,
		FirstLineMemory,
		LineStart,
		LineNumber,
		SearchMode,
		SearchBatch,
		SearchObject,
		DrawMode,
		DrawStart,
		DrawBatch,
		Draw,
		DrawWindow,
		ObjectWait,
		ObjectTile,
		ObjectLow,
		ObjectHigh,
		ObjectEnd,
		Pixel,
		DrawEnd,
		HBlank,
		HBlankBlock,
		HBlankPalettes,
		LineEnd,
		NextLine,
		AbortedLine,
		AbortedLineNumber,
		VBlankLineNumber,
		VBlankCompare,
		VBlankMode,
		VBlankLineEnd,
		LastLineNumber,
		LastLineCompare,
		LastLineReset,
		LastLineCompareZero,
		LastLineLate,
		FrameEnd
	}

	private Stage _stage;
	private int _batchLength;

	private bool IsDesynced => _position is >= FirstDesyncedPosition and < LineStart;

	private void Sleep( Stage next, int cycles )
	{
		_stage = next;
		_cycles -= cycles * 2;
	}

	private bool RunStage( bool canBatch )
	{
		switch ( _stage )
		{
			case Stage.SearchBatch or Stage.DrawBatch when canBatch && _cycles < _batchLength * 2:
				return false;
			case <= Stage.FirstLineMemory:
				RunFirstLine();
				break;
			case <= Stage.DrawStart:
				RunSearch();
				break;
			case <= Stage.Pixel:
				RunDrawing();
				break;
			case <= Stage.AbortedLineNumber:
				RunLineEnd();
				break;
			default:
				RunVBlank();
				break;
		}

		return true;
	}

	private void RunFirstLine()
	{
		switch ( _stage )
		{
			case Stage.PowerOn:
				PowerOn();
				break;
			case Stage.LcdOff:
				FinishPicture( true );
				Sleep( Stage.LcdOff, Gb.FrameLength );
				break;
			case Stage.FirstLine:
				StartFirstLine();
				break;
			case Stage.FirstLineBlocked:
				_isOamWriteBlocked = true;
				_lineCycles += 2;
				UpdateStat();
				Sleep( Stage.FirstLineDraw, 2 );
				break;
			case Stage.FirstLineDraw:
				_objectCount = _lineObjectCount = 0;
				CurrentMode = _interruptMode = Mode.Draw;
				_isOamReadBlocked = _isOamWriteBlocked = true;
				_isVramReadBlocked = _isVramWriteBlocked = gb.IsDoubleSpeed || !gb.IsColor;
				_lineCycles += 10;
				Sleep( Stage.FirstLinePalettes, 2 );
				break;
			case Stage.FirstLinePalettes:
				_isPaletteBlocked = true;
				_lineCycles += 3;
				Sleep( Stage.FirstLineMemory, 3 );
				break;
			case Stage.FirstLineMemory:
				_isVramReadBlocked = _isVramWriteBlocked = true;
				_isWindowActive = false;
				StartDrawing();
				break;
		}
	}

	private void PowerOn()
	{
		_windowCheckPhase = _unsyncedCycles;
		_hasJustCheckedWindow = false;
		if ( !IsLcdOn )
			Sleep( Stage.LcdOff, Math.Max( Gb.FrameLength - _cyclesSinceFrame, 0 ) );
		else if ( gb.IsColor )
			StartFirstLine();
		else
			Sleep( Stage.FirstLine, 1 );
	}

	private void StartFirstLine()
	{
		_line = 0;
		_windowLine = NoWindowLine;
		_isWindowLineReached = false;
		_position = LineStart;
		_isScrolledFinely = false;
		_comparedLine = 0;
		CurrentMode = Mode.HBlank;
		_interruptMode = Mode.None;
		SetMemoryBlocked( false );
		_isPaletteBlocked = false;
		_lineCycles = SearchLength - 4;
		UpdateStat();
		Sleep( Stage.FirstLineBlocked, SearchLength - 4 );
	}

	private void StartLine()
	{
		CheckWindowLine();
		_isOamWriteBlocked = gb.IsColor && !gb.IsDoubleSpeed;
		_searchedRow = 0;
		Sleep( Stage.LineStart, 2 );
	}

	private void RunSearch()
	{
		switch ( _stage )
		{
			case Stage.LineStart:
				_isOamWriteBlocked = gb.IsColor;
				Sleep( Stage.LineNumber, 1 );
				break;
			case Stage.LineNumber:
				ShowLineNumber();
				Sleep( Stage.SearchMode, 1 );
				break;
			case Stage.SearchMode:
				EnterSearchMode();
				break;
			case Stage.SearchBatch:
				SearchNextObject();
				break;
			case Stage.SearchObject:
				FinishObjectSearch();
				break;
			case Stage.DrawMode:
				_isPaletteBlocked = true;
				_lineCycles += 2;
				Sleep( Stage.DrawStart, 2 );
				break;
			case Stage.DrawStart:
				StartDrawing();
				break;
		}
	}

	private void ShowLineNumber()
	{
		gb.Io[Register.LY] = _line;
		_isOamReadBlocked = true;
		_comparedLine = _line != 0 ? NoLine : 0;
		if ( _line != 0 )
			_interruptMode = Mode.Search;
		if ( _line != 0 || !gb.IsColor )
			CurrentMode = Mode.HBlank;
		UpdateStat();
	}

	private void EnterSearchMode()
	{
		_isOamReadBlocked = _isOamWriteBlocked = true;
		CurrentMode = _interruptMode = Mode.Search;
		_comparedLine = _line;
		CheckWindowLine();
		UpdateStat();
		_interruptMode = Mode.None;
		UpdateStat();
		_objectCount = _lineObjectCount = _searchIndex = 0;
		_batchLength = SearchLength;
		if ( gb.Dma.IsActive || _isOamHidden )
			SearchNextObject();
		else
			_stage = Stage.SearchBatch;
	}

	private void EnterDrawMode()
	{
		_lineCycles = SearchLength + 7;
		_lineObjectCount = _objectCount;
		_searchedRow = NoRow;
		CurrentMode = _interruptMode = Mode.Draw;
		SetMemoryBlocked( true );
		_isPaletteBlocked = false;
		UpdateStat();
		Sleep( Stage.DrawMode, 3 );
	}

	private void RunLineEnd()
	{
		switch ( _stage )
		{
			case Stage.DrawEnd:
				FinishDrawing();
				break;
			case Stage.HBlank:
				EnterHBlank();
				_lineCycles += 2;
				Sleep( Stage.HBlankBlock, 2 );
				break;
			case Stage.HBlankBlock:
				_isPaletteBlocked = !gb.IsDoubleSpeed;
				if ( !gb.Cpu.IsSuspended )
					gb.Dma.StartOnHBlank();
				_lineCycles += 2;
				Sleep( Stage.HBlankPalettes, 2 );
				break;
			case Stage.HBlankPalettes:
				_isPaletteBlocked = false;
				bool isTooLong = _lineCycles > LineLength - 2;
				int left = isTooLong ? LineLength : LineLength - _lineCycles - 2;
				_lineCycles = 0;
				Sleep( isTooLong ? Stage.AbortedLine : Stage.LineEnd, left );
				break;
			case Stage.LineEnd:
				Sleep( Stage.NextLine, 2 );
				break;
			case Stage.NextLine:
				if ( _line != Height - 1 )
					_interruptMode = Mode.Search;
				_line++;
				StartNextLine();
				break;
			case Stage.AbortedLine:
				AbortLine();
				break;
			case Stage.AbortedLineNumber:
				gb.Io[Register.LY] = _line;
				_hasLateHBlankInterrupt |= IsDesynced;
				UpdateStat();
				_position = LineStart + 1;
				StartDrawing();
				break;
		}
	}

	private void EnterHBlank()
	{
		CurrentMode = _interruptMode = Mode.HBlank;
		SetMemoryBlocked( false );
		UpdateStat();
	}

	private void AbortLine()
	{
		if ( _line < Height )
			Screen.ClearRest( _line, _column );
		_column = Width;
		_objectCount = _lineObjectCount;
		_line++;
		CheckWindowLine();
		_lineCycles = 0;
		if ( _line != Height )
		{
			_lineCycles = 2;
			Sleep( Stage.AbortedLineNumber, 2 );
			return;
		}

		_hasLateHBlankInterrupt |= IsDesynced;
		_position = LineStart;
		_isScrolledFinely = false;
		StartVBlankLine();
	}

	private void StartNextLine()
	{
		if ( _line < Height )
			StartLine();
		else
			StartVBlankLine();
	}

	private void StartVBlankLine()
	{
		_comparedLine = NoLine;
		UpdateStat();
		Sleep( _line < LastLine ? Stage.VBlankLineNumber : Stage.LastLineNumber, 2 );
	}

	private void RunVBlank()
	{
		switch ( _stage )
		{
			case Stage.VBlankLineNumber:
				gb.Io[Register.LY] = _line;
				if ( _line == Height )
					RaiseSearchInterrupt();
				Sleep( Stage.VBlankCompare, 2 );
				break;
			case Stage.VBlankCompare:
				if ( _hasLateHBlankInterrupt )
					_interruptMode = Mode.HBlank;
				_hasLateHBlankInterrupt = false;
				Compare( _line );
				Sleep( Stage.VBlankMode, 1 );
				break;
			case Stage.VBlankMode:
				if ( _line == Height )
					EnterVBlank();
				_repeatCountdown = Math.Max( RepeatLength - _cycles, 0 );
				Sleep( Stage.VBlankLineEnd, LineLength - 5 );
				break;
			case Stage.VBlankLineEnd:
				_line++;
				StartVBlankLine();
				break;
			default:
				RunLastLine();
				break;
		}
	}

	private void EnterVBlank()
	{
		CurrentMode = _interruptMode = Mode.VBlank;
		gb.Io[Register.IF] |= Interrupt.VBlank;
		RaiseSearchInterrupt();
		UpdateStat();
		FinishPicture( false );
		_isFirstFrame = false;
	}

	private void RaiseSearchInterrupt()
	{
		if ( !_isInterruptLineHigh && (gb.Io[Register.STAT] & 0x20) != 0 )
			gb.Io[Register.IF] |= Interrupt.Stat;
	}

	private void RunLastLine()
	{
		switch ( _stage )
		{
			case Stage.LastLineNumber:
				gb.Io[Register.LY] = LastLine;
				Sleep( Stage.LastLineCompare, gb.IsColor ? 2 : 4 );
				break;
			case Stage.LastLineCompare:
				if ( !gb.IsColor )
					gb.Io[Register.LY] = 0;
				Compare( LastLine );
				Sleep( Stage.LastLineReset, gb.IsColor ? 4 : 2 );
				break;
			case Stage.LastLineReset:
				gb.Io[Register.LY] = 0;
				Compare( gb.IsColor ? LastLine : NoLine );
				Sleep( Stage.LastLineCompareZero, 4 );
				break;
			case Stage.LastLineCompareZero:
				Compare( 0 );
				Sleep( Stage.LastLineLate, 12 );
				break;
			case Stage.LastLineLate:
				Sleep( Stage.FrameEnd, LineLength - 24 );
				break;
			case Stage.FrameEnd:
				_line = 0;
				_isWindowLineReached = false;
				StartLine();
				break;
		}
	}

	private void Compare( int line )
	{
		_comparedLine = line;
		UpdateStat();
	}
}
