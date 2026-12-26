namespace Emulotl.Gb;

public sealed class GbJoypad( Gb gb )
{
	private const int KeyCount = 8;
	private const int SelectKey = 6;
	private const int StartKey = 7;
	private const int DirectionBounce = 0xFFF;
	private const int MenuKeyBounce = 0x1FFF;

	private readonly int[] _bounce = new int[KeyCount];
	private byte _keys;
	private bool _hasChanged;
	private bool _isStable;
	private int _switchDelay;
	private byte _switchValue;

	public bool IsAnyLineLow => (gb.Io[Register.JOYP] & 0xF) != 0xF;

	public void Reset()
	{
		Array.Clear( _bounce );
		_switchDelay = _switchValue = 0;
		_isStable = false;
		_hasChanged = true;
		gb.Io[Register.JOYP] = 0xCF;
	}

	public void SetButtons( byte keys )
	{
		for ( int key = 0; key < KeyCount; key++ )
		{
			if ( ((keys ^ _keys) >> key & 1) == 0 )
				continue;

			_isStable = false;
			_bounce[key] = key is SelectKey or StartKey ? MenuKeyBounce : DirectionBounce;
		}

		_keys = keys;
		_hasChanged = true;
	}

	public byte Read()
	{
		byte value = gb.Io[Register.JOYP];
		return _switchDelay != 0 ? (byte)(value & ~0x30 | _switchValue & 0x30) : value;
	}

	public void Write( byte value )
	{
		byte old = gb.Io[Register.JOYP];
		if ( (old & 0x30) == (value & 0x30) )
			return;

		if ( !gb.IsColor )
		{
			if ( _switchDelay != 0 )
				old = (byte)(_switchValue & 0xF0 | old & 0x0F);
			_switchValue = value;
			_switchDelay = Math.Max( _switchDelay, SwitchDelay( old >> 4 & 3, value >> 4 & 3 ) );
			if ( _switchDelay != 0 )
			{
				value &= old;
				_isStable = false;
			}
		}

		gb.Io[Register.JOYP] = (byte)(value & 0xF0 | old & 0x0F);
		Update();
	}

	public void Run( int cycles )
	{
		if ( _isStable )
		{
			if ( _hasChanged )
				Update();
			return;
		}

		_isStable = true;
		bool needsUpdate = _hasChanged;
		if ( _switchDelay != 0 )
		{
			_isStable = false;
			_switchDelay = Math.Max( _switchDelay - cycles, 0 );
			if ( _switchDelay == 0 )
			{
				gb.Io[Register.JOYP] = (byte)(_switchValue & 0xF0 | gb.Io[Register.JOYP] & 0x0F);
				needsUpdate = true;
			}
		}

		for ( int key = 0; key < KeyCount; key++ )
		{
			if ( _bounce[key] == 0 )
				continue;

			_isStable = false;
			needsUpdate = true;
			_bounce[key] = Math.Max( _bounce[key] - cycles, 0 );
		}

		if ( needsUpdate )
			Update();
	}

	public void DoSavestate( Savestate file )
	{
		file.Section( "JOYP" );
		file.VarArray( _bounce );
		file.Var( ref _isStable );
		file.Var( ref _switchDelay );
		file.Var( ref _switchValue );
		_hasChanged = true;
	}

	private void Update()
	{
		_hasChanged = false;
		byte old = gb.Io[Register.JOYP];
		int lines = (old >> 4 & 3) switch
		{
			0 => PressedKeys( 0 ) | PressedKeys( 4 ),
			1 => PressedKeys( 4 ),
			2 => PressedDirections(),
			_ => 0
		};

		gb.Io[Register.JOYP] = (byte)(0xC0 | old & 0x30 | ~lines & 0xF);
		if ( (old & 0xF & lines) != 0 )
			gb.Io[Register.IF] |= Interrupt.Joypad;
	}

	private int PressedDirections()
	{
		int keys = PressedKeys( 0 );
		if ( (keys & 1) != 0 )
			keys &= ~2;
		if ( (keys & 4) != 0 )
			keys &= ~8;
		return keys;
	}

	private int PressedKeys( int first )
	{
		int keys = 0;
		for ( int i = 0; i < 4; i++ )
		{
			if ( IsPressed( first + i ) )
				keys |= 1 << i;
		}

		return keys;
	}

	private bool IsPressed( int key )
	{
		bool isPressed = (_keys >> key & 1) != 0;
		int bounce = _bounce[key];
		if ( bounce == 0 || (bounce & 0x3FF) > 0x300 )
			return isPressed;

		int noise = (ushort)(((key << 5) + gb.Timer.Divider) * 17 ^ gb.Video.PendingCycles * 13) >> 3;
		return noise < bounce ? !isPressed : isPressed;
	}

	private static int SwitchDelay( int from, int to ) => (from | to << 2) switch
	{
		0x4 or 0x6 or 0xC or 0xE => 48,
		0x8 or 0x9 or 0xD => 24,
		_ => 0
	};
}
