namespace Emulotl.Gb;

public sealed partial class GbVideo
{
	private const int PaletteColors = 32;
	private const int AutoIncrement = 0x80;

	private readonly ushort[] _colors = new ushort[PaletteColors * 2];

	public void WriteRegister( int register, byte value )
	{
		switch ( register )
		{
			case Register.LCDC:
				WriteControl( value );
				break;
			case Register.STAT:
				WriteStat( value );
				break;
			case Register.LY:
				break;
			case Register.LYC:
				WriteLineCompare( value );
				break;
			case Register.WY:
				gb.Io[register] = value;
				_isWindowCheckDue = true;
				break;
			case Register.WX:
				gb.Io[register] = value;
				UpdateWindowGlitch();
				break;
			default:
				gb.Io[register] = value;
				break;
		}
	}

	public byte ReadPalette( int register )
	{
		if ( _isPaletteBlocked )
			return 0xFF;

		int index = PaletteIndex( register );
		return (byte)(_colors[index >> 1] >> (index & 1) * 8);
	}

	public void WritePalette( int register, byte value )
	{
		if ( !_isPaletteBlocked )
		{
			int index = PaletteIndex( register );
			int shift = (index & 1) * 8;
			_colors[index >> 1] = (ushort)(_colors[index >> 1] & ~(0xFF << shift) | value << shift);
		}

		byte selection = gb.Io[register - 1];
		if ( (selection & AutoIncrement) != 0 )
			gb.Io[register - 1] = (byte)(selection + 1 | AutoIncrement);
	}

	public void WritePriorityMode( byte value )
	{
		bool canChange = !gb.HasBooted || (gb.Io[Register.KEY0] & 8) != 0;
		if ( canChange )
			_isPriorityByColumn = (value & 1) != 0;
		if ( canChange || gb.IsColorMode )
			gb.Io[Register.OPRI] = value;
	}

	private void ResetPalettes()
	{
		for ( int i = 0; i < _colors.Length; i++ )
			_colors[i] = gb.IsColor ? (ushort)(gb.NextRandom() | gb.NextRandom() << 8) : (ushort)(GbPalette.FirstShade + (i & 3));
	}

	private int PaletteIndex( int register ) => gb.Io[register - 1] & 0x3F | (register == Register.OBPD ? PaletteColors * 2 : 0);

	private ushort BackgroundColor( int color, int palette )
	{
		if ( !gb.IsColorMode )
			color = gb.Io[Register.BGP] >> color * 2 & 3;
		return ColorAt( palette * 4 + color );
	}

	private ushort ObjectColor( int color, int palette )
	{
		if ( !gb.IsColorMode )
			color = gb.Io[Register.OBP0 + palette] >> color * 2 & 3;
		return ColorAt( PaletteColors + palette * 4 + color );
	}

	private ushort ColorAt( int index ) => gb.IsColor ? (ushort)(_colors[index] & GbPalette.White) : _colors[index];

	private void WriteControl( byte value )
	{
		bool turnsOn = (value & Lcdc.Enable) != 0;
		if ( turnsOn && !IsLcdOn )
			TurnOn();
		else if ( !turnsOn && IsLcdOn )
			TurnOff();

		bool hidesObjects = !gb.IsColor && Has( Lcdc.Objects ) && (value & Lcdc.Objects) == 0;
		if ( hidesObjects && _isFetchingObject )
		{
			_lineCycles += _cycles / 2;
			_cycles = 0;
			_isObjectFetchAborted = true;
		}

		gb.Io[Register.LCDC] = value;
		_isWindowCheckDue = true;
	}

	private void TurnOn()
	{
		if ( _cyclesSinceFrame > LongestLcdOff )
			FinishPicture( true );
		_cycles = _lineCycles = _speedAlignment = 0;
		_stage = Stage.PowerOn;
		_isFirstFrame = true;
	}

	private void TurnOff()
	{
		_cycles = _lineCycles = _speedAlignment = 0;
		_stage = Stage.PowerOn;
		if ( CurrentMode != Mode.HBlank )
			gb.Dma.StartOnHBlank();

		gb.Io[Register.LY] = _line = 0;
		CurrentMode = Mode.HBlank;
		SetMemoryBlocked( false );
		_isPaletteBlocked = false;
		_comparedLine = 0;
		_searchedRow = NoRow;
		_isWindowLineReached = false;
	}

	private void WriteStat( byte value )
	{
		gb.Io[Register.STAT] = (byte)(gb.Io[Register.STAT] & 7 | value & ~7 | 0x80);
		bool isSearchStarting = _stage == Stage.SearchObject && _searchIndex == 0 && _cycles == 0;
		if ( gb.IsDoubleSpeed && isSearchStarting && (value & 0x20) != 0 )
		{
			_interruptMode = Mode.Search;
			UpdateStat();
			_interruptMode = Mode.None;
			return;
		}

		UpdateStat();
	}

	private void WriteLineCompare( byte value )
	{
		if ( _stage == Stage.LastLineLate && gb.IsColor )
		{
			Compare( LastLine );
			_comparedLine = 0;
		}

		gb.Io[Register.LYC] = value;
		if ( !gb.IsColor )
		{
			UpdateStat();
		}
		else if ( _stage == Stage.LastLineCompare )
		{
			Compare( LastLine );
			_comparedLine = NoLine;
		}
		else if ( _stage is not (Stage.LineStart or Stage.VBlankLineNumber or Stage.LastLineReset or Stage.LastLineCompareZero) )
		{
			UpdateStat();
		}
	}
}
