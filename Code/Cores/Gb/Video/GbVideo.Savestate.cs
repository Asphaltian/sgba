namespace Emulotl.Gb;

public sealed partial class GbVideo
{
	public void DoSavestate( Savestate file )
	{
		int stage = (int)_stage;
		int mode = (int)_interruptMode;
		file.Section( "VIDE" );
		file.VarArray( Vram );
		file.VarArray( Oam );
		file.VarArray( _colors );
		file.VarArray( Screen.Pixels );
		file.Var( ref Bank );
		file.Var( ref stage );
		file.Var( ref mode );
		file.Var( ref _cycles );
		file.Var( ref _lineCycles );
		file.Var( ref _cyclesSinceFrame );
		file.Var( ref _repeatCountdown );
		file.Var( ref _speedAlignment );
		file.Var( ref _batchLength );
		file.Var( ref _line );
		file.Var( ref _comparedLine );
		file.Var( ref _isInterruptLineHigh );
		file.Var( ref _isCompareLineHigh );
		file.Var( ref _hasLateHBlankInterrupt );
		file.Var( ref _isFirstFrame );
		_stage = (Stage)stage;
		_interruptMode = (Mode)mode;
		SaveBlocking( file );
		SaveDrawing( file );
		SaveFetcher( file );
		SaveObjects( file );
	}

	private void SaveBlocking( Savestate file )
	{
		file.Var( ref _isOamReadBlocked );
		file.Var( ref _isOamWriteBlocked );
		file.Var( ref _isVramReadBlocked );
		file.Var( ref _isVramWriteBlocked );
		file.Var( ref _isPaletteBlocked );
		file.Var( ref _isOamHidden );
		file.Var( ref _isVramHidden );
		file.Var( ref _isPaletteHidden );
	}

	private void SaveDrawing( Savestate file )
	{
		_background.DoSavestate( file );
		_objects.DoSavestate( file );
		file.Var( ref _position );
		file.Var( ref _column );
		file.Var( ref _windowLine );
		file.Var( ref _isWindowLineReached );
		file.Var( ref _isWindowCheckDue );
		file.Var( ref _hasJustCheckedWindow );
		file.Var( ref _isWindowActive );
		file.Var( ref _isWindowStarting );
		file.Var( ref _isWindowPixelCanceled );
		file.Var( ref _hasWindowDesync );
		file.Var( ref _insertsPixel );
		file.Var( ref _isScrolledFinely );
		file.Var( ref _windowCheckPhase );
	}

	private void SaveFetcher( Savestate file )
	{
		int step = (int)_fetchStep;
		file.Var( ref step );
		_fetchStep = (FetchStep)step;
		file.Var( ref _tile );
		file.Var( ref _tileAttributes );
		file.Var( ref _tileLow );
		file.Var( ref _tileHigh );
		file.Var( ref _tileRow );
		file.Var( ref _windowTile );
		file.Var( ref _glitchData );
		file.Var( ref _busValue );
		file.Var( ref _mapAddress );
		file.Var( ref _dataAddress );
		file.Var( ref _usesFirstTileset );
		file.Var( ref _hasWindowGlitch );
	}

	private void SaveObjects( Savestate file )
	{
		file.VarArray( _objectIndex );
		file.VarArray( _objectX );
		file.VarArray( _objectY );
		file.Var( ref _objectCount );
		file.Var( ref _lineObjectCount );
		file.Var( ref _searchIndex );
		file.Var( ref _searchedRow );
		file.Var( ref _searchedY );
		file.Var( ref _searchedX );
		file.Var( ref _objectTile );
		file.Var( ref _objectFlags );
		file.Var( ref _objectLow );
		file.Var( ref _objectHigh );
		file.Var( ref _objectAddress );
		file.Var( ref _isFetchingObject );
		file.Var( ref _isObjectFetchAborted );
		file.Var( ref _isPriorityByColumn );
	}
}
