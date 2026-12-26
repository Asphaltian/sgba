namespace Emulotl.Gb;

public sealed partial class GbVideo( Gb gb )
{
	public const int Width = 160;
	public const int Height = 144;

	private const int LineLength = 456;
	private const int SearchLength = 80;
	private const int LastLine = Gb.FrameLength / LineLength - 1;
	private const int RepeatLength = Height * LineLength * 2 + 3640;
	private const int LongestLcdOff = 10 * LineLength;
	private const int VramSize = 0x4000;
	private const int BankSize = 0x2000;
	private const int OamSize = 0xA0;
	private const int NoLine = 0xFFFF;
	private const int NoRow = -1;

	private enum Mode
	{
		None = -1,
		HBlank,
		VBlank,
		Search,
		Draw
	}

	private int _cycles;
	private int _unsyncedCycles;
	private int _lineCycles;
	private int _cyclesSinceFrame;
	private int _repeatCountdown;
	private int _speedAlignment;
	private byte _line;
	private int _comparedLine;
	private Mode _interruptMode;
	private bool _isInterruptLineHigh;
	private bool _isCompareLineHigh;
	private bool _hasLateHBlankInterrupt;
	private bool _isFirstFrame;

	private bool _isOamReadBlocked;
	private bool _isOamWriteBlocked;
	private bool _isVramReadBlocked;
	private bool _isVramWriteBlocked;
	private bool _isPaletteBlocked;
	private bool _isOamHidden;
	private bool _isVramHidden;
	private bool _isPaletteHidden;

	public byte[] Vram { get; } = new byte[VramSize];
	public byte[] Oam { get; } = new byte[OamSize];
	public GbScreen Screen { get; } = new();
	public int Bank;
	public bool HasWindowJustMoved;
	public bool HasTilesetGlitch;

	public int PendingCycles => _cycles;
	public bool IsMisaligned => (_speedAlignment & 7) != 0;
	public bool IsStartingObjectSearch => _stage == Stage.SearchMode;
	public bool IsFirstPixelOrFetchingObject => _position == 0 || _isFetchingObject;

	private bool IsLcdOn => Has( Lcdc.Enable );

	private Mode CurrentMode
	{
		get => (Mode)(gb.Io[Register.STAT] & 3);
		set => gb.Io[Register.STAT] = (byte)(gb.Io[Register.STAT] & ~3 | (int)value);
	}

	public void Reset()
	{
		Screen.EmptyPixel = gb.IsColor ? GbPalette.White : GbPalette.ShadeOff;
		Array.Clear( Vram );
		Bank = 0;
		_stage = Stage.PowerOn;
		_cycles = _lineCycles = _cyclesSinceFrame = _repeatCountdown = _speedAlignment = 0;
		_line = 0;
		_comparedLine = 0;
		_interruptMode = Mode.HBlank;
		_isInterruptLineHigh = _isCompareLineHigh = _hasLateHBlankInterrupt = _isFirstFrame = false;
		HasWindowJustMoved = HasTilesetGlitch = false;
		SetMemoryBlocked( false );
		_isPaletteBlocked = false;
		UnblockAfterStop();
		ResetDrawing();
		ResetObjects();
		ResetPalettes();
	}

	public void Run( int cycles )
	{
		if ( IsLcdOn )
			_speedAlignment += cycles;
		Run( cycles, false );
	}

	public void Sync() => Run( 0, true );

	public void UpdateStat()
	{
		if ( !IsLcdOn )
			return;

		if ( gb.Dma.IsActive && CurrentMode == Mode.Search )
			CurrentMode = Mode.HBlank;
		CompareLine();

		int enables = gb.Io[Register.STAT];
		bool isHigh = _interruptMode switch
		{
			Mode.HBlank => (enables & 0x08) != 0,
			Mode.VBlank => (enables & 0x10) != 0,
			Mode.Search => (enables & 0x20) != 0,
			_ => false
		};
		isHigh |= (enables & 0x40) != 0 && _isCompareLineHigh;
		if ( isHigh && !_isInterruptLineHigh )
			gb.Io[Register.IF] |= Interrupt.Stat;
		_isInterruptLineHigh = isHigh;
	}

	public void FinishDma()
	{
		if ( _stage != Stage.SearchObject )
			return;

		gb.Io[Register.STAT] |= (byte)Mode.Search;
		UpdateStat();
	}

	public void BlockForStop()
	{
		_isOamHidden = !_isOamReadBlocked;
		_isVramHidden = !_isVramReadBlocked;
		_isPaletteHidden = !_isPaletteBlocked;
	}

	public void UnblockAfterStop() => _isOamHidden = _isVramHidden = _isPaletteHidden = false;

	public byte ReadVram( ushort address )
	{
		if ( !gb.Dma.IsActive )
			Sync();
		if ( _isVramReadBlocked && !gb.Dma.IsReading )
			return 0xFF;

		int target = address;
		bool isUpperMap = (address & 0x1000) != 0;
		bool wasUpperTile = (_dataAddress & 0x1000) != 0;
		if ( _stage == Stage.HBlank && !gb.IsColor )
		{
			if ( isUpperMap && !wasUpperTile )
				target &= ~0x1000;
		}
		else if ( _stage == Stage.HBlank && !gb.IsDoubleSpeed )
		{
			if ( !isUpperMap && wasUpperTile )
				return ReplaceBusValue( target );
			target = isUpperMap ? _mapAddress : _dataAddress;
		}

		ReplaceBusValue( target );
		return _busValue;
	}

	public void WriteVram( ushort address, byte value )
	{
		Sync();
		if ( !_isVramWriteBlocked )
			Vram[BankedAddress( address )] = value;
	}

	public void WriteFromBlock( int address, byte value )
	{
		int target = BankedAddress( address );
		Vram[target] = value;
		if ( _isVramWriteBlocked )
			Vram[target ^ BankSize] = value;
	}

	private void Run( int cycles, bool isForced )
	{
		if ( _isWindowLineReached )
			_isWindowCheckDue = false;
		else if ( _isWindowCheckDue )
		{
			isForced = true;
			cycles = RunToWindowCheck( cycles );
		}

		if ( IsLcdOn && _lineCycles * 2 + cycles + _cycles > LineLength * 2 )
			cycles = AbortLongLine( cycles, isForced );

		if ( _hasLateHBlankInterrupt && cycles != 0 && _line < Height )
		{
			_hasLateHBlankInterrupt = false;
			_interruptMode = Mode.HBlank;
			UpdateStat();
			_interruptMode = Mode.Draw;
		}

		_cyclesSinceFrame += cycles / 2;
		_windowCheckPhase += cycles;
		_repeatCountdown = Math.Max( _repeatCountdown - cycles, 0 );
		if ( gb.Cpu.IsStopped && !gb.IsColor )
		{
			if ( _cyclesSinceFrame >= Gb.FrameLength )
				FinishPicture( true );
			return;
		}

		_unsyncedCycles = cycles;
		_cycles += cycles;
		while ( _cycles > 0 && RunStage( !isForced ) ) ;
	}

	private int RunToWindowCheck( int cycles )
	{
		int offset = gb.IsDoubleSpeed ? 6 : gb.IsColor ? 0 : 2;
		int wait = 8 - (_windowCheckPhase + offset & 7);
		if ( cycles < wait )
			return cycles;

		_isWindowCheckDue = false;
		Run( wait, true );
		CheckWindowLine();
		if ( _stage == Stage.Pixel && gb.IsColor && !gb.IsDoubleSpeed )
			_hasJustCheckedWindow = true;
		return cycles - wait;
	}

	private int AbortLongLine( int cycles, bool isForced )
	{
		int first = LineLength * 2 - _lineCycles * 2 + _cycles;
		Run( first, isForced );
		if ( _stage == Stage.HBlank )
		{
			CurrentMode = _interruptMode = Mode.HBlank;
			UpdateStat();
		}

		_stage = Stage.AbortedLine;
		_cycles = 0;
		return cycles - first;
	}

	private bool Has( byte flag ) => (gb.Io[Register.LCDC] & flag) != 0;

	private int BankedAddress( int address ) => address & BankSize - 1 | Bank << 13;

	private byte ReplaceBusValue( int address )
	{
		byte old = _busValue;
		_busValue = Vram[BankedAddress( address )];
		return old;
	}

	private void SetMemoryBlocked( bool isBlocked )
	{
		_isOamReadBlocked = _isOamWriteBlocked = isBlocked;
		_isVramReadBlocked = _isVramWriteBlocked = isBlocked;
	}

	private void CompareLine()
	{
		if ( _comparedLine == NoLine && gb.IsColor )
			return;

		bool isEqual = _comparedLine == gb.Io[Register.LYC];
		if ( isEqual || _comparedLine != NoLine )
			_isCompareLineHigh = isEqual;
		gb.Io[Register.STAT] = (byte)(gb.Io[Register.STAT] & ~4 | (isEqual ? 4 : 0));
	}

	private void CheckWindowLine()
	{
		int line = gb.IsColor && !gb.IsDoubleSpeed ? _line : (byte)_comparedLine;
		_isWindowLineReached |= IsLcdOn && Has( Lcdc.Window ) && gb.Io[Register.WY] == line;
	}

	private void FinishPicture( bool isIdle )
	{
		_cyclesSinceFrame = 0;
		bool isRepeated = gb.IsColor && !isIdle && _repeatCountdown > 0 && _isFirstFrame;
		if ( !isRepeated )
		{
			bool isStopped = !gb.IsColor && gb.Cpu.IsStopped && IsLcdOn;
			if ( isStopped )
				Screen.Fill( GbPalette.FirstShade );
			else if ( !IsLcdOn || _isFirstFrame )
				Screen.Fill( Screen.EmptyPixel );
			Screen.Publish();
		}

		gb.FinishPicture();
	}
}
