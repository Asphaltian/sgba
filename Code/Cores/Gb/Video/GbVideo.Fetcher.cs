namespace Emulotl.Gb;

public sealed partial class GbVideo
{
	private const int FirstMap = 0x1800;
	private const int SecondMap = 0x1C00;
	private const int SignedTiles = 0x1000;
	private const int TileSize = 0x10;
	private const int MapWidth = 32;

	private enum FetchStep
	{
		Tile,
		TileEnd,
		Low,
		LowEnd,
		High,
		HighEnd,
		Push
	}

	private FetchStep _fetchStep;
	private byte _tile;
	private byte _tileAttributes;
	private byte _tileLow;
	private byte _tileHigh;
	private byte _tileRow;
	private byte _windowTile;
	private byte _glitchData;
	private byte _busValue;
	private int _mapAddress;
	private int _dataAddress;
	private bool _usesFirstTileset;
	private bool _hasWindowGlitch;

	private byte BackgroundRow => _isWindowActive ? _windowLine : (byte)(_line + gb.Io[Register.SCY]);

	private void ResetFetcher()
	{
		_fetchStep = FetchStep.Tile;
		_tile = _tileAttributes = _tileLow = _tileHigh = _tileRow = _windowTile = _glitchData = _busValue = 0;
		_mapAddress = _dataAddress = 0;
		_usesFirstTileset = _hasWindowGlitch = false;
	}

	private void AdvanceFetcher()
	{
		switch ( _fetchStep )
		{
			case FetchStep.Tile:
				UpdateWindowGlitch();
				_mapAddress = FindTile();
				_fetchStep = FetchStep.TileEnd;
				break;
			case FetchStep.TileEnd:
				FetchTile();
				_fetchStep = FetchStep.Low;
				break;
			case FetchStep.Low:
				UpdateWindowGlitch();
				_dataAddress = FindTileData();
				_fetchStep = FetchStep.LowEnd;
				break;
			case FetchStep.LowEnd:
				_tileLow = _hasWindowGlitch ? _tileHigh : FetchTileData();
				_fetchStep = FetchStep.High;
				break;
			case FetchStep.High:
				UpdateWindowGlitch();
				_dataAddress = FindTileData() + 1;
				_fetchStep = FetchStep.HighEnd;
				break;
			case FetchStep.HighEnd:
				FinishTile();
				break;
			default:
				PushTile();
				break;
		}
	}

	private void UpdateWindowGlitch()
	{
		if ( !gb.IsColor )
			return;

		if ( !Has( Lcdc.Window ) || !_isWindowLineReached )
			_hasWindowGlitch = false;
		else if ( WindowColumn == 0 )
			_hasWindowGlitch = _position is >= LineStart and <= ScrolledStart || _position == ScrolledStart + 1 && _isScrolledFinely;
		else
			_hasWindowGlitch = (byte)(_position + 7 + (_isWindowStarting ? 1 : 0)) == WindowColumn;
	}

	private int FindTile()
	{
		_isWindowActive &= Has( Lcdc.Window );
		int map = Has( _isWindowActive ? Lcdc.WindowMap : Lcdc.BackgroundMap ) ? SecondMap : FirstMap;
		int scroll = gb.Io[Register.SCX];
		int column;
		if ( _isWindowActive )
			column = _windowTile;
		else if ( (byte)(_position + 16) < 8 )
			column = scroll / 8;
		else
			column = (scroll + _position + (gb.IsColor && !_isFetchingObject ? 7 : 8)) / 8 % MapWidth;

		_tileRow = BackgroundRow;
		return map + column + _tileRow / 8 * MapWidth;
	}

	private void FetchTile()
	{
		if ( _hasWindowGlitch )
			return;

		SyncDma();
		_tile = ReadForPicture( _mapAddress );
		if ( gb.IsColor )
			_tileAttributes = ReadForPicture( _mapAddress + BankSize );
	}

	private int FindTileData()
	{
		byte row = gb.IsColor ? _tileRow : BackgroundRow;
		_usesFirstTileset = Has( Lcdc.Tileset );
		return TileDataAddress( _tile, _tileAttributes, row );
	}

	private int TileDataAddress( byte tile, byte attributes, byte row )
	{
		int address = Has( Lcdc.Tileset ) ? tile * TileSize : (sbyte)tile * TileSize + SignedTiles;
		if ( (attributes & TileFlags.Bank) != 0 )
			address += BankSize;
		int flip = (attributes & TileFlags.FlipY) != 0 ? 7 : 0;
		return address + (row & 7 ^ flip) * 2;
	}

	private byte FetchTileData()
	{
		SyncDma();
		if ( HasTilesetGlitch && !_usesFirstTileset )
			return _glitchData;

		byte data = ReadForPicture( _dataAddress );
		if ( HasTilesetGlitch || _fetchStep == FetchStep.HighEnd )
			_glitchData = data;
		return HasTilesetGlitch && _tile < 0x80 ? _tile : data;
	}

	private void FinishTile()
	{
		_tileHigh = _hasWindowGlitch ? _tileLow : FetchTileData();
		if ( _isWindowActive )
			_windowTile = (byte)((_windowTile + 1) % MapWidth);
		if ( _hasWindowGlitch )
			_fetchStep = FetchStep.Push;
		else
			PushTile();
	}

	private void PushTile()
	{
		_fetchStep = FetchStep.Push;
		if ( _background.Count > 0 )
			return;

		if ( _isWindowLineReached && !Has( Lcdc.Window ) && !gb.IsColor && !_isWindowPixelCanceled )
		{
			byte column = (byte)(_position + 7);
			if ( WindowColumn == (column > Width + 7 ? 0 : column) )
			{
				_background.InsertBlank();
				return;
			}
		}

		_background.PushTile( _tileLow, _tileHigh, _tileAttributes );
		_fetchStep = FetchStep.Tile;
	}

	private byte ReadForPicture( int address )
	{
		if ( _isVramHidden )
			return 0xFF;

		if ( gb.Dma.IsBlockRunning )
		{
			gb.Dma.BlockConflict = address;
			return 0;
		}

		return Vram[gb.Dma.ConflictWithVideo( address )];
	}

	private void SyncDma()
	{
		if ( !gb.Dma.IsActive )
			return;

		int elapsed = _unsyncedCycles - _cycles;
		if ( elapsed == 0 )
			return;

		_unsyncedCycles = _cycles;
		if ( !gb.IsDoubleSpeed )
			elapsed >>= 1;
		int pending = gb.Dma.PendingCycles;
		gb.Dma.Run( elapsed );
		gb.Dma.PendingCycles = pending - elapsed;
	}
}
