namespace Emulotl.Gb;

public sealed partial class Sm83( Gb gb )
{
	private const byte Zero = 0x80;
	private const byte Subtract = 0x40;
	private const byte HalfCarry = 0x20;
	private const byte Carry = 0x10;
	private const int SpeedSwitchLength = 0x20008;

	private byte _a, _f, _b, _c, _d, _e, _h, _l;
	private ushort _sp, _pc;
	private bool _interruptsEnabled;
	private bool _togglesInterrupts;
	private bool _hasHaltBug;
	private bool _justHalted;
	private int _pending;

	public bool IsHalted;
	public bool IsStopped;
	public bool IsSuspended => IsHalted || IsStopped;
	public ushort ProgramCounter => _pc;
	public ushort LastAddress { get; private set; }

	private ushort BC
	{
		get => (ushort)(_b << 8 | _c);
		set => (_b, _c) = ((byte)(value >> 8), (byte)value);
	}

	private ushort DE
	{
		get => (ushort)(_d << 8 | _e);
		set => (_d, _e) = ((byte)(value >> 8), (byte)value);
	}

	private ushort HL
	{
		get => (ushort)(_h << 8 | _l);
		set => (_h, _l) = ((byte)(value >> 8), (byte)value);
	}

	public void Reset()
	{
		_a = _f = _b = _c = _d = _e = _h = _l = 0;
		_sp = _pc = 0;
		_interruptsEnabled = _togglesInterrupts = _hasHaltBug = _justHalted = false;
		_pending = 0;
		IsHalted = IsStopped = false;
	}

	public void Step()
	{
		if ( IsStopped )
		{
			WaitForButton();
			return;
		}

		if ( IsHalted && !gb.IsColor && !_justHalted )
			gb.Advance( 2 );

		int interrupts = gb.InterruptEnable & gb.Io[Register.IF] & Interrupt.All;
		if ( IsHalted )
			gb.Advance( gb.IsColor || _justHalted ? 4 : 2 );
		_justHalted = false;

		bool takesInterrupts = _interruptsEnabled;
		if ( _togglesInterrupts )
		{
			_interruptsEnabled = !_interruptsEnabled;
			_togglesInterrupts = false;
		}

		if ( interrupts != 0 && (takesInterrupts || IsHalted) )
		{
			Wake();
			if ( takesInterrupts )
				EnterInterrupt();
		}
		else if ( !IsHalted )
		{
			RunInstruction();
		}

		Flush();
	}

	public void DoSavestate( Savestate file )
	{
		file.Section( "SM83" );
		file.Var( ref _a );
		file.Var( ref _f );
		file.Var( ref _b );
		file.Var( ref _c );
		file.Var( ref _d );
		file.Var( ref _e );
		file.Var( ref _h );
		file.Var( ref _l );
		file.Var( ref _sp );
		file.Var( ref _pc );
		file.Var( ref _interruptsEnabled );
		file.Var( ref _togglesInterrupts );
		file.Var( ref _hasHaltBug );
		file.Var( ref _justHalted );
		file.Var( ref IsHalted );
		file.Var( ref IsStopped );
	}

	private void RunInstruction()
	{
		byte opcode = Fetch();
		if ( gb.Dma.IsBlockActive )
			gb.Dma.RunBlock();

		if ( _hasHaltBug )
		{
			_pc--;
			_hasHaltBug = false;
		}

		Execute( opcode );
	}

	private void WaitForButton()
	{
		gb.Advance( 4 );
		if ( !gb.Joypad.IsAnyLineLow )
			return;

		LeaveStop();
		gb.Advance( 8 );
	}

	private void Wake()
	{
		IsHalted = false;
		gb.Dma.ResumeBlock();
		gb.Dma.Run( 4 );
		gb.SpeedSwitchHalt = 0;
	}

	private void EnterInterrupt()
	{
		Fetch();
		TouchAddress( _pc );
		_pc--;
		gb.Video.CorruptOam( _sp );
		Idle();
		Write( --_sp, (byte)(_pc >> 8) );

		int queue = gb.InterruptEnable;
		if ( _sp == 0xFF00 + Register.IF + 1 )
		{
			_sp--;
			queue &= WriteInterruptFlags( (byte)_pc );
		}
		else
		{
			Write( --_sp, (byte)_pc );
			queue &= gb.Io[Register.IF] & Interrupt.All;
		}

		if ( queue != 0 )
		{
			int index = System.Numerics.BitOperations.TrailingZeroCount( queue );
			_pending -= 2;
			Flush();
			_pending = 2;
			gb.Io[Register.IF] &= (byte)~(1 << index);
			_pc = (ushort)(index * 8 + 0x40);
		}
		else
		{
			_pc = 0;
		}

		_interruptsEnabled = false;
	}

	private byte WriteInterruptFlags( byte value )
	{
		gb.Advance( _pending );
		LastAddress = 0xFF00 + Register.IF;
		byte old = (byte)(gb.Io[Register.IF] & Interrupt.All);
		gb.Memory.Write( 0xFF00 + Register.IF, value );
		_pending = 4;
		return old;
	}

	private void Halt()
	{
		Read( _pc );
		_pending = 0;
		if ( (gb.InterruptEnable & gb.Io[Register.IF] & Interrupt.All) != 0 )
		{
			if ( _interruptsEnabled )
				_pc--;
			else
				_hasHaltBug = true;
		}
		else
		{
			IsHalted = true;
			gb.Dma.RememberMode();
		}

		_justHalted = true;
	}

	private void Stop()
	{
		Flush();
		gb.Memory.Read( _pc );
		bool isButtonHeld = gb.Joypad.IsAnyLineLow;
		bool switchesSpeed = (gb.Io[Register.KEY1] & 1) != 0 && !isButtonHeld;
		bool leavesAtOnce = switchesSpeed || isButtonHeld;
		bool hasInterrupt = (gb.InterruptEnable & gb.Io[Register.IF] & Interrupt.All) != 0;
		if ( !isButtonHeld )
		{
			if ( !leavesAtOnce )
				gb.Dma.Run( 0 );
			EnterStop();
		}

		if ( !hasInterrupt )
			Fetch();

		if ( switchesSpeed )
		{
			Flush();
			gb.SwitchSpeed( hasInterrupt ? 0 : SpeedSwitchLength );
		}

		if ( !leavesAtOnce )
			return;

		LeaveStop();
		if ( hasInterrupt )
		{
			gb.SpeedSwitchHalt = 0;
			return;
		}

		gb.Dma.Run( 0 );
		IsHalted = true;
		_justHalted = true;
		gb.Dma.RememberMode();
	}

	private void EnterStop()
	{
		gb.Memory.Write( 0xFF00 + Register.DIV, 0 );
		if ( !_interruptsEnabled )
			gb.Timer.HoldDivider();
		IsStopped = true;
		gb.Dma.RememberMode();
		gb.Video.BlockForStop();
	}

	private void LeaveStop()
	{
		IsStopped = false;
		gb.Dma.ResumeBlock();
		gb.Dma.Run( 4 );
		gb.Video.UnblockAfterStop();
	}

	private byte Fetch() => Read( _pc++ );

	private ushort FetchWord()
	{
		int low = Fetch();
		return (ushort)(low | Fetch() << 8);
	}

	private byte Read( ushort address )
	{
		if ( _pending != 0 )
			gb.Advance( _pending );
		LastAddress = address;
		byte value = gb.Memory.Read( address );
		_pending = 4;
		return value;
	}

	private void Idle() => _pending += 4;

	private void TouchAddress( ushort address )
	{
		if ( _pending != 0 )
			gb.Advance( _pending );
		LastAddress = address;
		gb.Video.CorruptOam( address );
		_pending = 4;
	}

	private void Flush()
	{
		if ( _pending != 0 )
			gb.Advance( _pending );
		_pending = 0;
	}
}
