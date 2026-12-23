namespace Emulotl.Gba;

public partial class ArmCore
{
	private void ExecuteArm()
	{
		uint opcode = _prefetch0;
		_prefetch0 = _prefetch1;
		_prefetch1 = Memory.Load32( Gprs[15] );
		Cycles += 1 + Memory.WaitstatesSeq32[ActiveRegion];

		uint cond = opcode >> 28;
		if ( cond != 0xE && !CheckCondition( cond ) )
		{
			Gprs[15] += 4;
			return;
		}

		switch ( (opcode >> 25) & 7 )
		{
			case 0:
				ExecuteArmRegister( opcode );
				break;
			case 1:
				if ( (opcode & 0x01900000) != 0x01000000 )
					ArmDataProcessing( opcode );
				else if ( (opcode & 0x00200000) != 0 )
					ArmMsr( opcode );
				else
					RaiseUndefined( opcode );
				break;
			case 2:
				ArmSingleTransfer( opcode );
				break;
			case 3:
				if ( (opcode & 0x10) != 0 )
					RaiseUndefined( opcode );
				else
					ArmSingleTransfer( opcode );
				break;
			case 4:
				ArmBlockTransfer( opcode );
				break;
			case 5:
				ArmBranch( opcode );
				break;
			case 6:
				EmuLog.Write( LogCategory.Core, LogLevel.Error, "Stub opcode: {0:x8}", opcode );
				break;
			case 7:
				if ( (opcode & 0x01000000) != 0 )
					ArmSwi( opcode );
				else
					RaiseUndefined( opcode );
				break;
		}

		if ( !_prefetchFlushed )
			Gprs[15] += ThumbMode ? 2u : 4u;
	}

	private void ExecuteArmRegister( uint opcode )
	{
		uint type = (opcode >> 4) & 0xF;
		uint op = (opcode >> 20) & 0x1F;

		if ( type == 9 )
		{
			if ( op < 4 )
				ArmMultiply( opcode );
			else if ( op is >= 8 and < 16 )
				ArmMultiplyLong( opcode );
			else if ( op is 0x10 or 0x14 )
				ArmSwap( opcode );
			else
				RaiseUndefined( opcode );
			return;
		}

		if ( (type & 9) == 9 )
		{
			if ( type == 0xB || (op & 1) != 0 )
				ArmHalfwordTransfer( opcode );
			else
				RaiseUndefined( opcode );
			return;
		}

		if ( (op & 0x19) != 0x10 )
			ArmDataProcessing( opcode );
		else if ( type == 0 && (op & 2) == 0 )
			ArmMrs( opcode );
		else if ( type == 0 )
			ArmMsr( opcode );
		else if ( op == 0x12 && type == 1 )
			ArmBx( opcode );
		else if ( op == 0x12 && type == 7 )
			Cycles = InstructionStartCycles;
		else
			RaiseUndefined( opcode );
	}

	private void ArmDataProcessing( uint opcode )
	{
		uint op = (opcode >> 21) & 0xF;
		bool setFlags = ((opcode >> 20) & 1) != 0;
		uint rn = (opcode >> 16) & 0xF;
		uint rd = (opcode >> 12) & 0xF;

		uint operand1 = Gprs[rn];
		bool isRegShift = ((opcode >> 25) & 1) == 0 && ((opcode >> 4) & 1) != 0;
		if ( rn == 15 && isRegShift ) operand1 += 4;

		uint operand2;
		bool shiftCarry = FlagC;

		if ( ((opcode >> 25) & 1) != 0 )
		{
			uint imm = opcode & 0xFF;
			uint rotate = ((opcode >> 8) & 0xF) * 2;
			if ( rotate != 0 )
			{
				operand2 = Ror( imm, (int)rotate );
				shiftCarry = (operand2 & 0x80000000) != 0;
			}
			else
			{
				operand2 = imm;
			}
		}
		else
		{
			operand2 = GetShifterOperand( opcode, out shiftCarry );
		}

		uint result;
		bool writeDest = true;

		switch ( op )
		{
			case 0x0:
				result = operand1 & operand2;
				if ( setFlags ) SetLogicFlags( result, shiftCarry );
				break;
			case 0x1:
				result = operand1 ^ operand2;
				if ( setFlags ) SetLogicFlags( result, shiftCarry );
				break;
			case 0x2:
				result = operand1 - operand2;
				if ( setFlags ) SetSubFlags( operand1, operand2, result );
				break;
			case 0x3:
				result = operand2 - operand1;
				if ( setFlags ) SetSubFlags( operand2, operand1, result );
				break;
			case 0x4:
				result = operand1 + operand2;
				if ( setFlags ) SetAddFlags( operand1, operand2, result );
				break;
			case 0x5:
				result = operand1 + operand2 + (FlagC ? 1u : 0u);
				if ( setFlags ) SetAdcFlags( operand1, operand2, FlagC );
				break;
			case 0x6:
				result = operand1 - operand2 - (FlagC ? 0u : 1u);
				if ( setFlags ) SetSbcFlags( operand1, operand2, FlagC );
				break;
			case 0x7:
				result = operand2 - operand1 - (FlagC ? 0u : 1u);
				if ( setFlags ) SetSbcFlags( operand2, operand1, FlagC );
				break;
			case 0x8:
				result = operand1 & operand2;
				if ( setFlags ) SetLogicFlags( result, shiftCarry );
				writeDest = false;
				break;
			case 0x9:
				result = operand1 ^ operand2;
				if ( setFlags ) SetLogicFlags( result, shiftCarry );
				writeDest = false;
				break;
			case 0xA:
				result = operand1 - operand2;
				if ( setFlags ) SetSubFlags( operand1, operand2, result );
				writeDest = false;
				break;
			case 0xB:
				result = operand1 + operand2;
				if ( setFlags ) SetAddFlags( operand1, operand2, result );
				writeDest = false;
				break;
			case 0xC:
				result = operand1 | operand2;
				if ( setFlags ) SetLogicFlags( result, shiftCarry );
				break;
			case 0xD:
				result = operand2;
				if ( setFlags ) SetLogicFlags( result, shiftCarry );
				break;
			case 0xE:
				result = operand1 & ~operand2;
				if ( setFlags ) SetLogicFlags( result, shiftCarry );
				break;
			case 0xF:
				result = ~operand2;
				if ( setFlags ) SetLogicFlags( result, shiftCarry );
				break;
			default:
				result = 0;
				break;
		}

		if ( writeDest )
		{
			Gprs[rd] = result;
			if ( rd == 15 )
			{
				if ( setFlags && PrivilegeMode != PrivilegeMode.User && PrivilegeMode != PrivilegeMode.System )
				{
					uint spsr = GetSpsr();
					SetCpsr( spsr );
				}
				_prefetchFlushed = true;
			}
		}
	}

	private uint GetShifterOperand( uint opcode, out bool carryOut )
	{
		uint rm = opcode & 0xF;
		uint val = Gprs[rm];

		uint shiftType = (opcode >> 5) & 3;
		uint shiftAmount;
		bool regShift = ((opcode >> 4) & 1) != 0;

		if ( rm == 15 && regShift ) val += 4;

		if ( regShift )
		{
			uint rs = (opcode >> 8) & 0xF;
			shiftAmount = (rs == 15 ? Gprs[15] + 4 : Gprs[rs]) & 0xFF;
			Cycles += 1;

			if ( shiftAmount == 0 )
			{
				carryOut = FlagC;
				return val;
			}

			switch ( shiftType )
			{
				case 0:
					if ( shiftAmount < 32 ) { carryOut = ((val >> (int)(32 - shiftAmount)) & 1) != 0; return val << (int)shiftAmount; }
					if ( shiftAmount == 32 ) { carryOut = (val & 1) != 0; return 0; }
					carryOut = false; return 0;
				case 1:
					if ( shiftAmount < 32 ) { carryOut = ((val >> (int)(shiftAmount - 1)) & 1) != 0; return val >> (int)shiftAmount; }
					if ( shiftAmount == 32 ) { carryOut = (val & 0x80000000) != 0; return 0; }
					carryOut = false; return 0;
				case 2:
					if ( shiftAmount >= 32 ) { carryOut = (val & 0x80000000) != 0; return carryOut ? 0xFFFFFFFF : 0; }
					carryOut = ((val >> (int)(shiftAmount - 1)) & 1) != 0;
					return (uint)((int)val >> (int)shiftAmount);
				case 3:
					shiftAmount &= 31;
					if ( shiftAmount == 0 ) { carryOut = (val & 0x80000000) != 0; return val; }
					uint ror = Ror( val, (int)shiftAmount );
					carryOut = (ror & 0x80000000) != 0;
					return ror;
			}
		}
		else
		{
			shiftAmount = (opcode >> 7) & 0x1F;

			switch ( shiftType )
			{
				case 0:
					if ( shiftAmount == 0 ) { carryOut = FlagC; return val; }
					carryOut = ((val >> (int)(32 - shiftAmount)) & 1) != 0;
					return val << (int)shiftAmount;
				case 1:
					if ( shiftAmount == 0 ) { carryOut = (val & 0x80000000) != 0; return 0; }
					carryOut = ((val >> (int)(shiftAmount - 1)) & 1) != 0;
					return val >> (int)shiftAmount;
				case 2:
					if ( shiftAmount == 0 ) { carryOut = (val & 0x80000000) != 0; return carryOut ? 0xFFFFFFFF : 0; }
					carryOut = ((val >> (int)(shiftAmount - 1)) & 1) != 0;
					return (uint)((int)val >> (int)shiftAmount);
				case 3:
					if ( shiftAmount == 0 )
					{
						carryOut = (val & 1) != 0;
						return (FlagC ? 0x80000000u : 0) | (val >> 1);
					}
					uint ror = Ror( val, (int)shiftAmount );
					carryOut = (ror & 0x80000000) != 0;
					return ror;
			}
		}

		carryOut = FlagC;
		return val;
	}

	private void ArmMultiply( uint opcode )
	{
		uint rd = (opcode >> 16) & 0xF;
		uint rn = (opcode >> 12) & 0xF;
		uint rs = (opcode >> 8) & 0xF;
		uint rm = opcode & 0xF;
		bool accumulate = ((opcode >> 21) & 1) != 0;
		bool setFlags = ((opcode >> 20) & 1) != 0;

		if ( rd != 15 && (!accumulate || rn != 15) )
		{
			uint rsVal = Gprs[rs];
			uint result = Gprs[rm] * rsVal;
			if ( accumulate ) result += Gprs[rn];

			int mulWait = MultiplyExtraCycles( rsVal ) + (accumulate ? 1 : 0);
			Cycles += Memory.MemoryStall( mulWait );

			Gprs[rd] = result;

			if ( setFlags )
			{
				FlagN = (result & 0x80000000) != 0;
				FlagZ = result == 0;
			}
		}

		AddNonseqCycles32();
	}

	private void ArmMultiplyLong( uint opcode )
	{
		uint rdHi = (opcode >> 16) & 0xF;
		uint rdLo = (opcode >> 12) & 0xF;
		uint rs = (opcode >> 8) & 0xF;
		uint rm = opcode & 0xF;
		bool isSigned = ((opcode >> 22) & 1) != 0;
		bool accumulate = ((opcode >> 21) & 1) != 0;
		bool setFlags = ((opcode >> 20) & 1) != 0;

		if ( rdHi != 15 && rdLo != 15 )
		{
			int longWait = accumulate ? 2 : 1;
			if ( isSigned )
				longWait += MultiplyExtraCycles( Gprs[rs] );
			else
				longWait += MultiplyExtraCyclesUnsigned( Gprs[rs] );
			Cycles += Memory.MemoryStall( longWait );

			long result;
			if ( isSigned )
				result = (long)(int)Gprs[rm] * (int)Gprs[rs];
			else
				result = (long)((ulong)Gprs[rm] * Gprs[rs]);

			if ( accumulate )
				result += (long)(((ulong)Gprs[rdHi] << 32) | Gprs[rdLo]);

			Gprs[rdLo] = (uint)result;
			Gprs[rdHi] = (uint)(result >> 32);

			if ( setFlags )
			{
				FlagN = (Gprs[rdHi] & 0x80000000) != 0;
				FlagZ = result == 0;
			}
		}

		AddNonseqCycles32();
	}

	private void ArmSwap( uint opcode )
	{
		uint rn = (opcode >> 16) & 0xF;
		uint rd = (opcode >> 12) & 0xF;
		uint rm = opcode & 0xF;
		uint value;

		if ( (opcode & 0x00400000) != 0 )
		{
			value = Load8( Gprs[rn] );
			Store8( Gprs[rn], (byte)Gprs[rm] );
		}
		else
		{
			value = Load32( Gprs[rn] );
			Store32( Gprs[rn], Gprs[rm] );
		}
		Gprs[rd] = value;
	}

	private void ArmHalfwordTransfer( uint opcode )
	{
		uint offset = (opcode & 0x00400000) != 0
			? ((opcode >> 4) & 0xF0) | (opcode & 0xF)
			: Gprs[opcode & 0xF];

		ArmTransfer( opcode, offset, (opcode & 0x00100000) == 0 ? ArmTransferType.Store16 : ((opcode >> 5) & 3) switch
		{
			1 => ArmTransferType.Load16,
			2 => ArmTransferType.Load8Signed,
			_ => ArmTransferType.Load16Signed
		} );
	}

	private void ArmSingleTransfer( uint opcode )
	{
		uint offset = (opcode & 0x02000000) == 0
			? opcode & 0xFFF
			: ApplyShift( Gprs[opcode & 0xF], (opcode >> 5) & 3, (opcode >> 7) & 0x1F );

		ArmTransferType type = (opcode & 0x00100000) != 0
			? (opcode & 0x00400000) != 0 ? ArmTransferType.Load8 : ArmTransferType.Load32
			: (opcode & 0x00400000) != 0 ? ArmTransferType.Store8 : ArmTransferType.Store32;

		ArmTransfer( opcode, offset, type );
	}

	private void ArmTransfer( uint opcode, uint offset, ArmTransferType type )
	{
		uint rn = (opcode >> 16) & 0xF;
		uint rd = (opcode >> 12) & 0xF;
		bool preIndex = (opcode & 0x01000000) != 0;
		bool writeBack = !preIndex || (opcode & 0x00200000) != 0;

		uint value = Gprs[rd];
		if ( rd == 15 )
			value += 4;

		uint address = Gprs[rn];
		uint indexed = (opcode & 0x00800000) != 0 ? address + offset : address - offset;
		if ( preIndex )
			address = indexed;

		bool isLoad = type <= ArmTransferType.Load16Signed;
		if ( isLoad && writeBack )
			WriteBack( rn, indexed );

		switch ( type )
		{
			case ArmTransferType.Load32: Gprs[rd] = Load32( address ); break;
			case ArmTransferType.Load16: Gprs[rd] = Load16( address ); break;
			case ArmTransferType.Load8: Gprs[rd] = Load8( address ); break;
			case ArmTransferType.Load8Signed: Gprs[rd] = (uint)(sbyte)Load8( address ); break;
			case ArmTransferType.Load16Signed: Gprs[rd] = Load16Signed( address ); break;
			case ArmTransferType.Store32: Store32( address, value ); break;
			case ArmTransferType.Store16: Store16( address, (ushort)value ); break;
			case ArmTransferType.Store8: Store8( address, (byte)value ); break;
		}

		AddNonseqCycles32();

		if ( isLoad && rd == 15 )
			_prefetchFlushed = true;
		else if ( !isLoad && writeBack )
			WriteBack( rn, indexed );
	}

	private void WriteBack( uint rn, uint address )
	{
		Gprs[rn] = address;
		if ( rn == 15 )
			_prefetchFlushed = true;
	}

	private void ArmBlockTransfer( uint opcode )
	{
		uint rn = (opcode >> 16) & 0xF;
		uint regList = opcode & 0xFFFF;
		bool before = (opcode & 0x01000000) != 0;
		bool decrement = (opcode & 0x00800000) == 0;
		bool psr = (opcode & 0x00400000) != 0;
		bool writeBack = (opcode & 0x00200000) != 0;
		bool isLoad = (opcode & 0x00100000) != 0;
		bool loadsPc = isLoad && (regList == 0 || (regList & 0x8000) != 0);

		uint address = Gprs[rn];
		PrivilegeMode mode = PrivilegeMode;
		bool userBank = psr && !loadsPc;
		if ( userBank )
			SetPrivilegeMode( PrivilegeMode.System );

		if ( isLoad )
		{
			address = LoadMultiple( address, regList, decrement, before );
			if ( writeBack && (regList & (1u << (int)rn)) == 0 )
				Gprs[rn] = address;
		}
		else
		{
			address = StoreMultiple( address, regList, decrement, before );
			if ( writeBack )
				Gprs[rn] = address;
		}

		if ( userBank )
			SetPrivilegeMode( mode );
		else if ( psr && mode != PrivilegeMode.User && mode != PrivilegeMode.System )
			SetCpsr( GetSpsr() );

		AddNonseqCycles32();
		if ( loadsPc )
			_prefetchFlushed = true;
	}

	private void ArmBranch( uint opcode )
	{
		bool link = ((opcode >> 24) & 1) != 0;
		int offset = (int)(opcode & 0x00FFFFFF);
		if ( (offset & 0x800000) != 0 )
			offset |= unchecked((int)0xFF000000);
		offset <<= 2;

		if ( link )
			Gprs[14] = Gprs[15] - 4;

		Gprs[15] = (uint)(Gprs[15] + offset);
		_prefetchFlushed = true;
	}

	private void ArmBx( uint opcode )
	{
		uint rm = opcode & 0xF;
		uint addr = Gprs[rm];
		ThumbMode = (addr & 1) != 0;
		Gprs[15] = addr & ~1u;
		_prefetchFlushed = true;
	}

	private void ArmSwi( uint opcode )
	{
		uint comment = (opcode >> 16) & 0xFF;
		if ( Gba.Bios.HandleSwi( comment ) )
			return;

		RaiseSwi();
	}

	private void ArmMrs( uint opcode )
	{
		uint rd = (opcode >> 12) & 0xF;
		bool useSPSR = ((opcode >> 22) & 1) != 0;
		Gprs[rd] = useSPSR ? GetSpsr() : GetCpsrRaw();
	}

	private void ArmMsr( uint opcode )
	{
		bool useSPSR = ((opcode >> 22) & 1) != 0;
		uint mask = 0;
		if ( (opcode & 0x00080000u) != 0 ) mask |= 0xFF000000u;
		if ( (opcode & 0x00010000u) != 0 ) mask |= 0x000000FFu;

		uint operand;
		if ( ((opcode >> 25) & 1) != 0 )
		{
			uint imm = opcode & 0xFF;
			uint rotate = ((opcode >> 8) & 0xF) * 2;
			operand = Ror( imm, (int)rotate );
		}
		else
		{
			operand = Gprs[opcode & 0xF];
		}

		if ( useSPSR )
		{
			mask &= PsrUserMask | PsrPrivMask | PsrStateMask;
			uint spsr = GetSpsr();
			SetSpsr( (spsr & ~mask) | (operand & mask) | 0x00000010u );
		}
		else
		{
			if ( (mask & PsrUserMask) != 0 )
			{
				FlagN = (operand & 0x80000000u) != 0;
				FlagZ = (operand & 0x40000000u) != 0;
				FlagC = (operand & 0x20000000u) != 0;
				FlagV = (operand & 0x10000000u) != 0;
			}
			if ( (mask & PsrStateMask) != 0 )
			{
				ThumbMode = (operand & PsrStateMask) != 0;
			}
			if ( PrivilegeMode != PrivilegeMode.User && (mask & PsrPrivMask) != 0 )
			{
				SetPrivilegeMode( (PrivilegeMode)((operand & 0x0Fu) | 0x10u) );
				IrqDisable = (operand & 0x80u) != 0;
				FiqDisable = (operand & 0x40u) != 0;
			}

			Gba.Io.TestIrq();

			if ( ThumbMode )
			{
				_prefetch0 = 0x46C0;
				_prefetch1 &= 0xFFFF;
				Gprs[15] += 2;
			}
			else
			{
				_prefetch0 = Memory.Load32( Gprs[15] - 4 );
				_prefetch1 = Memory.Load32( Gprs[15] );
			}
		}
	}
}

internal enum ArmTransferType
{
	Load32,
	Load16,
	Load8,
	Load8Signed,
	Load16Signed,
	Store32,
	Store16,
	Store8
}
