namespace Emulotl.Gb;

public sealed partial class Sm83
{
	private void Execute( byte opcode )
	{
		if ( opcode == 0x76 )
			Halt();
		else if ( opcode is >= 0x40 and < 0x80 )
			SetOperand( opcode >> 3, GetOperand( opcode ) );
		else if ( opcode is >= 0x80 and < 0xC0 )
			Calculate( opcode >> 3, GetOperand( opcode ) );
		else if ( opcode < 0x40 )
			ExecuteLow( opcode );
		else
			ExecuteHigh( opcode );
	}

	private void ExecuteLow( byte opcode )
	{
		switch ( opcode & 0x0F )
		{
			case 0x01:
				SetPair( opcode >> 4, FetchWord() );
				return;
			case 0x02:
				Write( IndirectAddress( opcode >> 4 ), _a );
				return;
			case 0x03:
				TouchAddress( GetPair( opcode >> 4 ) );
				SetPair( opcode >> 4, (ushort)(GetPair( opcode >> 4 ) + 1) );
				return;
			case 0x04 or 0x0C:
				SetOperand( opcode >> 3, Increment( GetOperand( opcode >> 3 ) ) );
				return;
			case 0x05 or 0x0D:
				SetOperand( opcode >> 3, Decrement( GetOperand( opcode >> 3 ) ) );
				return;
			case 0x06 or 0x0E:
				SetOperand( opcode >> 3, Fetch() );
				return;
			case 0x09:
				AddToHL( GetPair( opcode >> 4 ) );
				return;
			case 0x0A:
				_a = Read( IndirectAddress( opcode >> 4 ) );
				return;
			case 0x0B:
				TouchAddress( GetPair( opcode >> 4 ) );
				SetPair( opcode >> 4, (ushort)(GetPair( opcode >> 4 ) - 1) );
				return;
		}

		switch ( opcode )
		{
			case 0x00:
				break;
			case 0x08:
				ushort address = FetchWord();
				Write( address, (byte)_sp );
				Write( (ushort)(address + 1), (byte)(_sp >> 8) );
				break;
			case 0x10:
				Stop();
				break;
			case 0x18:
				sbyte offset = (sbyte)Fetch();
				TouchAddress( _pc );
				_pc = (ushort)(_pc + offset);
				break;
			case 0x20 or 0x28 or 0x30 or 0x38:
				JumpRelative( IsConditionMet( opcode ) );
				break;
			case 0x07 or 0x0F or 0x17 or 0x1F:
				_a = Rotate( opcode >> 3, _a );
				_f &= Carry;
				break;
			case 0x27:
				AdjustDecimal();
				break;
			case 0x2F:
				_a = (byte)~_a;
				_f |= Subtract | HalfCarry;
				break;
			case 0x37:
				_f = (byte)(_f & Zero | Carry);
				break;
			case 0x3F:
				_f = (byte)((_f ^ Carry) & (Zero | Carry));
				break;
		}
	}

	private void ExecuteHigh( byte opcode )
	{
		switch ( opcode )
		{
			case 0xC0 or 0xC8 or 0xD0 or 0xD8:
				Idle();
				if ( IsConditionMet( opcode ) )
					Return();
				break;
			case 0xC1 or 0xD1 or 0xE1:
				SetPair( opcode >> 4 & 3, PopWord() );
				break;
			case 0xF1:
				ushort flags = PopWord();
				_a = (byte)(flags >> 8);
				_f = (byte)(flags & 0xF0);
				break;
			case 0xC2 or 0xCA or 0xD2 or 0xDA:
				Jump( IsConditionMet( opcode ) );
				break;
			case 0xC3:
				Jump( true );
				break;
			case 0xC4 or 0xCC or 0xD4 or 0xDC:
				Call( IsConditionMet( opcode ) );
				break;
			case 0xCD:
				Call( true );
				break;
			case 0xC5 or 0xD5 or 0xE5:
				PushWord( GetPair( opcode >> 4 & 3 ) );
				break;
			case 0xF5:
				PushWord( (ushort)(_a << 8 | _f) );
				break;
			case 0xC6 or 0xCE or 0xD6 or 0xDE or 0xE6 or 0xEE or 0xF6 or 0xFE:
				Calculate( opcode >> 3, Fetch() );
				break;
			case 0xC7 or 0xCF or 0xD7 or 0xDF or 0xE7 or 0xEF or 0xF7 or 0xFF:
				PushWord( _pc );
				_pc = (ushort)(opcode & 0x38);
				break;
			case 0xC9:
				Return();
				break;
			case 0xD9:
				Return();
				_interruptsEnabled = true;
				break;
			case 0xCB:
				ExecuteBits( Fetch() );
				break;
			case 0xE0:
				Write( (ushort)(0xFF00 | Fetch()), _a );
				break;
			case 0xF0:
				_a = Read( (ushort)(0xFF00 | Fetch()) );
				break;
			case 0xE2:
				Write( (ushort)(0xFF00 | _c), _a );
				break;
			case 0xF2:
				_a = Read( (ushort)(0xFF00 | _c) );
				break;
			case 0xEA:
				Write( FetchWord(), _a );
				break;
			case 0xFA:
				_a = Read( FetchWord() );
				break;
			case 0xE8:
				ushort sum = AddToStackPointer();
				Idle();
				_sp = sum;
				break;
			case 0xF8:
				HL = AddToStackPointer();
				break;
			case 0xE9:
				_pc = HL;
				break;
			case 0xF9:
				_sp = HL;
				TouchAddress( HL );
				break;
			case 0xF3:
				_interruptsEnabled = false;
				break;
			case 0xFB:
				_togglesInterrupts |= !_interruptsEnabled;
				break;
			default:
				gb.InterruptEnable = 0;
				IsHalted = true;
				break;
		}
	}

	private void ExecuteBits( byte opcode )
	{
		int bit = opcode >> 3 & 7;
		byte value = GetOperand( opcode );
		switch ( opcode >> 6 )
		{
			case 0:
				value = Rotate( bit, value );
				SetOperand( opcode, value );
				_f = (byte)(_f & Carry | (value == 0 ? Zero : 0));
				break;
			case 1:
				_f = (byte)(_f & Carry | HalfCarry | ((value >> bit & 1) == 0 ? Zero : 0));
				break;
			case 2:
				SetOperand( opcode, (byte)(value & ~(1 << bit)) );
				break;
			default:
				SetOperand( opcode, (byte)(value | 1 << bit) );
				break;
		}
	}

	private byte GetOperand( int index ) => (index & 7) switch
	{
		0 => _b,
		1 => _c,
		2 => _d,
		3 => _e,
		4 => _h,
		5 => _l,
		6 => Read( HL ),
		_ => _a
	};

	private void SetOperand( int index, byte value )
	{
		switch ( index & 7 )
		{
			case 0: _b = value; break;
			case 1: _c = value; break;
			case 2: _d = value; break;
			case 3: _e = value; break;
			case 4: _h = value; break;
			case 5: _l = value; break;
			case 6: Write( HL, value ); break;
			default: _a = value; break;
		}
	}

	private ushort GetPair( int index ) => index switch
	{
		0 => BC,
		1 => DE,
		2 => HL,
		_ => _sp
	};

	private void SetPair( int index, ushort value )
	{
		switch ( index )
		{
			case 0: BC = value; break;
			case 1: DE = value; break;
			case 2: HL = value; break;
			default: _sp = value; break;
		}
	}

	private ushort IndirectAddress( int index ) => index switch
	{
		0 => BC,
		1 => DE,
		2 => HL++,
		_ => HL--
	};

	private bool IsConditionMet( byte opcode ) => (opcode >> 3 & 3) switch
	{
		0 => (_f & Zero) == 0,
		1 => (_f & Zero) != 0,
		2 => (_f & Carry) == 0,
		_ => (_f & Carry) != 0
	};

	private void Jump( bool isTaken )
	{
		ushort address = FetchWord();
		if ( !isTaken )
			return;

		Idle();
		_pc = address;
	}

	private void JumpRelative( bool isTaken )
	{
		sbyte offset = (sbyte)Fetch();
		if ( !isTaken )
			return;

		_pc = (ushort)(_pc + offset);
		TouchAddress( _pc );
	}

	private void Call( bool isTaken )
	{
		ushort address = FetchWord();
		if ( !isTaken )
			return;

		PushWord( _pc );
		_pc = address;
	}

	private void Return()
	{
		_pc = PopWord();
		Idle();
	}

	private void PushWord( ushort value )
	{
		TouchAddress( _sp );
		Write( --_sp, (byte)(value >> 8) );
		Write( --_sp, (byte)value );
	}

	private ushort PopWord()
	{
		int low = Read( _sp++ );
		return (ushort)(low | Read( _sp++ ) << 8);
	}

	private void SetFlags( bool isZero, bool isSubtraction, bool hasHalfCarry, bool hasCarry )
	{
		_f = (byte)((isZero ? Zero : 0) | (isSubtraction ? Subtract : 0) | (hasHalfCarry ? HalfCarry : 0) | (hasCarry ? Carry : 0));
	}

	private void Calculate( int operation, byte value )
	{
		int carry = _f >> 4 & 1;
		switch ( operation & 7 )
		{
			case 0:
				Add( value, 0 );
				break;
			case 1:
				Add( value, carry );
				break;
			case 2:
				_a = Compare( value, 0 );
				break;
			case 3:
				_a = Compare( value, carry );
				break;
			case 4:
				_a &= value;
				SetFlags( _a == 0, false, true, false );
				break;
			case 5:
				_a ^= value;
				SetFlags( _a == 0, false, false, false );
				break;
			case 6:
				_a |= value;
				SetFlags( _a == 0, false, false, false );
				break;
			default:
				Compare( value, 0 );
				break;
		}
	}

	private void Add( byte value, int carry )
	{
		int result = _a + value + carry;
		SetFlags( (byte)result == 0, false, (_a & 0xF) + (value & 0xF) + carry > 0xF, result > 0xFF );
		_a = (byte)result;
	}

	private byte Compare( byte value, int carry )
	{
		int result = _a - value - carry;
		SetFlags( (byte)result == 0, true, (_a & 0xF) < (value & 0xF) + carry, result < 0 );
		return (byte)result;
	}

	private byte Increment( byte value )
	{
		value++;
		_f = (byte)(_f & Carry | (value == 0 ? Zero : 0) | ((value & 0xF) == 0 ? HalfCarry : 0));
		return value;
	}

	private byte Decrement( byte value )
	{
		value--;
		_f = (byte)(_f & Carry | Subtract | (value == 0 ? Zero : 0) | ((value & 0xF) == 0xF ? HalfCarry : 0));
		return value;
	}

	private void AddToHL( ushort value )
	{
		int hl = HL;
		Idle();
		_f = (byte)(_f & Zero | ((hl & 0xFFF) + (value & 0xFFF) > 0xFFF ? HalfCarry : 0) | (hl + value > 0xFFFF ? Carry : 0));
		HL = (ushort)(hl + value);
	}

	private ushort AddToStackPointer()
	{
		int offset = (sbyte)Fetch();
		Idle();
		SetFlags( false, false, (_sp & 0xF) + (offset & 0xF) > 0xF, (_sp & 0xFF) + (offset & 0xFF) > 0xFF );
		return (ushort)(_sp + offset);
	}

	private byte Rotate( int operation, byte value )
	{
		int carry = _f >> 4 & 1;
		int last = (operation & 1) != 0 ? value & 1 : value >> 7;
		int result = operation switch
		{
			0 => value << 1 | value >> 7,
			1 => value >> 1 | value << 7,
			2 => value << 1 | carry,
			3 => value >> 1 | carry << 7,
			4 => value << 1,
			5 => value >> 1 | value & 0x80,
			6 => value >> 4 | value << 4,
			_ => value >> 1
		};
		_f = operation != 6 && last != 0 ? Carry : (byte)0;
		return (byte)result;
	}

	private void AdjustDecimal()
	{
		int result = _a;
		bool hasCarry = (_f & Carry) != 0;
		if ( (_f & Subtract) != 0 )
		{
			if ( (_f & HalfCarry) != 0 )
				result = result - 0x06 & 0xFF;
			if ( hasCarry )
				result -= 0x60;
		}
		else
		{
			if ( (_f & HalfCarry) != 0 || (result & 0x0F) > 0x09 )
				result += 0x06;
			if ( hasCarry || result > 0x9F )
				result += 0x60;
		}

		_a = (byte)result;
		_f = (byte)(_f & Subtract | (_a == 0 ? Zero : 0) | (hasCarry || (result & 0x100) != 0 ? Carry : 0));
	}
}
