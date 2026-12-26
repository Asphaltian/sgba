namespace Emulotl.Gb;

public sealed partial class GbVideo
{
	private const int ObjectsPerLine = 10;
	private const int ObjectSize = 4;
	private const int ObjectTotal = OamSize / ObjectSize;
	private const int LastEarlySearch = 37;

	private readonly byte[] _objectIndex = new byte[ObjectsPerLine];
	private readonly byte[] _objectX = new byte[ObjectsPerLine];
	private readonly byte[] _objectY = new byte[ObjectsPerLine];
	private int _objectCount;
	private int _lineObjectCount;
	private int _searchIndex;
	private int _searchedRow;
	private byte _searchedY;
	private byte _searchedX;
	private byte _objectTile;
	private byte _objectFlags;
	private byte _objectLow;
	private byte _objectHigh;
	private int _objectAddress;
	private bool _isFetchingObject;
	private bool _isObjectFetchAborted;
	private bool _isPriorityByColumn;

	private int ObjectPosition => _position is >= LineStart - 7 and <= LineStart + 7 ? 0 : (byte)(_position + 8);
	private int ObjectHeight => Has( Lcdc.TallObjects ) ? 16 : 8;

	private void ResetObjects()
	{
		_objectCount = _lineObjectCount = _searchIndex = _objectAddress = 0;
		_searchedRow = NoRow;
		_searchedY = _searchedX = _objectTile = _objectFlags = _objectLow = _objectHigh = 0;
		_isFetchingObject = _isObjectFetchAborted = false;
		_isPriorityByColumn = !gb.IsColor;
		for ( int i = 0; i < Oam.Length; i++ )
			Oam[i] = gb.IsColor ? (byte)0 : gb.Memory.RandomBits( 3, (i & 2) != 0 );
	}

	private void SearchNextObject()
	{
		if ( gb.IsColor )
			SearchObject();
		Sleep( Stage.SearchObject, 2 );
	}

	private void FinishObjectSearch()
	{
		if ( !gb.IsColor )
		{
			SearchObject();
			_searchedRow = (_searchIndex & ~1) * ObjectSize + 8;
		}

		if ( _searchIndex == LastEarlySearch )
		{
			_isVramReadBlocked = !gb.IsColor;
			_isVramWriteBlocked = _isPaletteBlocked = false;
			_isOamWriteBlocked = gb.IsColor;
		}

		if ( ++_searchIndex < ObjectTotal )
			SearchNextObject();
		else
			EnterDrawMode();
	}

	private void SearchObject()
	{
		bool isDuringDma = gb.Dma.IsActive;
		bool isSuspended = gb.Cpu.IsSuspended;
		if ( !isDuringDma || isSuspended )
		{
			_searchedY = ReadObject( _searchIndex * ObjectSize );
			_searchedX = ReadObject( _searchIndex * ObjectSize + 1 );
		}

		if ( _objectCount == ObjectsPerLine || isDuringDma && isSuspended && !gb.IsColor || _isOamHidden )
			return;

		int row = _line - (_searchedY - 16);
		if ( row >= 0 && row < ObjectHeight )
			AddObject();
	}

	private void AddObject()
	{
		int slot = 0;
		while ( slot < _objectCount && _objectX[slot] > _searchedX )
			slot++;

		int moved = _objectCount - slot;
		Array.Copy( _objectIndex, slot, _objectIndex, slot + 1, moved );
		Array.Copy( _objectX, slot, _objectX, slot + 1, moved );
		Array.Copy( _objectY, slot, _objectY, slot + 1, moved );
		_objectIndex[slot] = (byte)_searchIndex;
		_objectX[slot] = _searchedX;
		_objectY[slot] = _searchedY;
		_objectCount++;
	}

	private byte ReadObject( int address )
	{
		if ( _isOamHidden )
			return 0xFF;
		return gb.Dma.IsCopying ? gb.Dma.ReadObjectDuringCopy( address ) : Oam[address];
	}

	private void FetchObjects()
	{
		bool isFetchDue = _objectCount != 0 && (Has( Lcdc.Objects ) || gb.IsColor) && _objectX[_objectCount - 1] == ObjectPosition;
		if ( isFetchDue )
			WaitForFetcher();
		else
			FinishPixel();
	}

	private void WaitForFetcher()
	{
		bool isReady = _fetchStep >= FetchStep.HighEnd && _background.Count != 0;
		AdvanceFetcher();
		_lineCycles++;
		Sleep( isReady ? Stage.ObjectTile : Stage.ObjectWait, 1 );
	}

	private void RunObjectFetch()
	{
		if ( _isObjectFetchAborted && _stage != Stage.ObjectEnd )
		{
			FinishPixel();
			return;
		}

		int slot = _objectCount - 1;
		switch ( _stage )
		{
			case Stage.ObjectWait:
				WaitForFetcher();
				break;
			case Stage.ObjectTile:
				AdvanceFetcher();
				SyncDma();
				_objectTile = ReadObject( _objectIndex[slot] * ObjectSize + 2 );
				_objectFlags = ReadObject( _objectIndex[slot] * ObjectSize + 3 );
				_searchedY = _objectTile;
				_lineCycles += 2;
				Sleep( Stage.ObjectLow, 2 );
				break;
			case Stage.ObjectLow:
				SyncDma();
				_objectAddress = ObjectDataAddress( _objectY[slot], _objectTile, _objectFlags );
				_objectLow = ReadForPicture( _objectAddress );
				_lineCycles += 2;
				Sleep( Stage.ObjectHigh, 2 );
				break;
			case Stage.ObjectHigh:
				_isFetchingObject = false;
				_lineCycles++;
				_objectAddress = ObjectDataAddress( _objectY[slot], _objectTile, _objectFlags );
				SyncDma();
				_objectHigh = ReadForPicture( _objectAddress + 1 );
				Sleep( Stage.ObjectEnd, 1 );
				break;
			case Stage.ObjectEnd:
				_objects.OverlayObject( _objectLow, _objectHigh, ObjectPalette( _objectFlags ), _objectFlags, _isPriorityByColumn ? 0 : _objectIndex[slot] );
				_glitchData = _isVramHidden ? (byte)0xFF : Vram[_objectAddress + 1];
				_objectCount--;
				FetchObjects();
				break;
		}
	}

	private int ObjectPalette( int flags )
	{
		return gb.IsColorMode ? flags & TileFlags.Palette : (flags & TileFlags.MonochromePalette) != 0 ? 1 : 0;
	}

	private int ObjectDataAddress( byte y, byte tile, byte flags )
	{
		int mask = ObjectHeight - 1;
		int row = _line - y & mask;
		if ( (flags & TileFlags.FlipY) != 0 )
			row ^= mask;
		int address = (Has( Lcdc.TallObjects ) ? tile & 0xFE : tile) * TileSize + row * 2;
		return gb.IsColorMode && (flags & TileFlags.Bank) != 0 ? address + BankSize : address;
	}
}
