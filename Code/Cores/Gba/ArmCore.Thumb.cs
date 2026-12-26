namespace Emulotl.Gba;

public partial class ArmCore
{
	private void ExecuteThumb()
	{
		uint opcode = _prefetch0 & 0xFFFF;
		_prefetch0 = _prefetch1;
		_prefetch1 = Memory.Load16( Gprs[15] );
		Cycles += 1 + Memory.WaitstatesSeq16[ActiveRegion];

		uint top = opcode >> 8;

		switch ( opcode >> 12 )
		{
			case 0:
				ThumbShiftImm( opcode );
				break;
			case 1:
				if ( (opcode & 0x1800) == 0x1800 )
					ThumbAddSub( opcode );
				else
					ThumbShiftImm( opcode );
				break;
			case 2:
				ThumbImmOp( opcode );
				break;
			case 3:
				ThumbImmOp( opcode );
				break;
			case 4:
				if ( (opcode & 0x0800) == 0 )
				{
					if ( (opcode & 0x0400) == 0 )
						ThumbAluOp( opcode );
					else
						ThumbHiRegBx( opcode );
				}
				else
					ThumbPcRelLoad( opcode );
				break;
			case 5:
				ThumbLoadStoreReg( opcode );
				break;
			case 6:
			case 7:
			case 8:
				ThumbLoadStoreImm( opcode );
				break;
			case 9:
				ThumbSpRelLoadStore( opcode );
				break;
			case 10:
				ThumbLoadAddress( opcode );
				break;
			case 11:
				if ( (opcode & 0x0F00) == 0 )
					ThumbSpOffset( opcode );
				else if ( (opcode & 0x0600) == 0x0400 )
					ThumbPushPop( opcode );
				else if ( (opcode & 0xFF00) == 0xBE00 )
					RunBreakpoint( opcode );
				else
					RaiseUndefined( opcode );
				break;
			case 12:
				ThumbBlockTransfer( opcode );
				break;
			case 13:
				if ( (opcode & 0x0F00) == 0x0F00 )
					ThumbSwi( opcode );
				else if ( (opcode & 0x0F00) == 0x0E00 )
					RaiseUndefined( opcode );
				else
					ThumbCondBranch( opcode );
				break;
			case 14:
				if ( (opcode & 0x0800) != 0 )
					RaiseUndefined( opcode );
				else
					ThumbBranch( opcode );
				break;
			case 15:
				ThumbBranchLink( opcode );
				break;
		}

		if ( !_prefetchFlushed )
			Gprs[15] += 2;
	}

	private void RunBreakpoint( uint opcode )
	{
		Cycles = InstructionStartCycles;
		if ( !Gba.Cheats.TryRunHook( Gprs[15] - 4, out ushort hidden ) )
		{
			RaiseUndefined( opcode );
			return;
		}

		_prefetch1 = _prefetch0;
		_prefetch0 = hidden;
		Gprs[15] -= 2;
	}

	private void ThumbShiftImm( uint opcode )
	{
		uint rd = opcode & 7;
		uint rm = (opcode >> 3) & 7;
		uint amount = (opcode >> 6) & 0x1F;
		uint op = (opcode >> 11) & 3;
		uint val = Gprs[rm];

		switch ( op )
		{
			case 0:
				if ( amount == 0 ) { Gprs[rd] = val; }
				else { FlagC = ((val >> (int)(32 - amount)) & 1) != 0; Gprs[rd] = val << (int)amount; }
				break;
			case 1:
				if ( amount == 0 ) { FlagC = (val & 0x80000000) != 0; Gprs[rd] = 0; }
				else { FlagC = ((val >> (int)(amount - 1)) & 1) != 0; Gprs[rd] = val >> (int)amount; }
				break;
			case 2:
				if ( amount == 0 ) { FlagC = (val & 0x80000000) != 0; Gprs[rd] = FlagC ? 0xFFFFFFFF : 0; }
				else { FlagC = ((val >> (int)(amount - 1)) & 1) != 0; Gprs[rd] = (uint)((int)val >> (int)amount); }
				break;
		}

		FlagN = (Gprs[rd] & 0x80000000) != 0;
		FlagZ = Gprs[rd] == 0;
	}

	private void ThumbAddSub( uint opcode )
	{
		uint rd = opcode & 7;
		uint rn = (opcode >> 3) & 7;
		bool isImm = ((opcode >> 10) & 1) != 0;
		bool isSub = ((opcode >> 9) & 1) != 0;

		uint operand = isImm ? (opcode >> 6) & 7 : Gprs[(opcode >> 6) & 7];
		uint a = Gprs[rn];

		if ( isSub )
		{
			Gprs[rd] = a - operand;
			SetSubFlags( a, operand, Gprs[rd] );
		}
		else
		{
			Gprs[rd] = a + operand;
			SetAddFlags( a, operand, Gprs[rd] );
		}
	}

	private void ThumbImmOp( uint opcode )
	{
		uint rd = (opcode >> 8) & 7;
		uint imm = opcode & 0xFF;
		uint op = (opcode >> 11) & 3;

		switch ( op )
		{
			case 0:
				Gprs[rd] = imm;
				FlagN = false;
				FlagZ = imm == 0;
				break;
			case 1:
				uint cmpResult = Gprs[rd] - imm;
				SetSubFlags( Gprs[rd], imm, cmpResult );
				break;
			case 2:
				{
					uint old = Gprs[rd];
					Gprs[rd] += imm;
					SetAddFlags( old, imm, Gprs[rd] );
				}
				break;
			case 3:
				{
					uint old = Gprs[rd];
					Gprs[rd] -= imm;
					SetSubFlags( old, imm, Gprs[rd] );
				}
				break;
		}
	}

	private void ThumbAluOp( uint opcode )
	{
		uint rd = opcode & 7;
		uint rm = (opcode >> 3) & 7;
		uint op = (opcode >> 6) & 0xF;
		uint a = Gprs[rd], b = Gprs[rm];
		uint result;

		switch ( op )
		{
			case 0x0: result = a & b; SetLogicFlags( result, FlagC ); Gprs[rd] = result; break;
			case 0x1: result = a ^ b; SetLogicFlags( result, FlagC ); Gprs[rd] = result; break;
			case 0x2:
				{
					uint shift = b & 0xFF;
					if ( shift == 0 ) { result = a; }
					else if ( shift < 32 ) { FlagC = ((a >> (int)(32 - shift)) & 1) != 0; result = a << (int)shift; }
					else if ( shift == 32 ) { FlagC = (a & 1) != 0; result = 0; }
					else { FlagC = false; result = 0; }
					FlagN = (result & 0x80000000) != 0; FlagZ = result == 0;
					Gprs[rd] = result;
					Cycles++;
				}
				break;
			case 0x3:
				{
					uint shift = b & 0xFF;
					if ( shift == 0 ) { result = a; }
					else if ( shift < 32 ) { FlagC = ((a >> (int)(shift - 1)) & 1) != 0; result = a >> (int)shift; }
					else if ( shift == 32 ) { FlagC = (a & 0x80000000) != 0; result = 0; }
					else { FlagC = false; result = 0; }
					FlagN = (result & 0x80000000) != 0; FlagZ = result == 0;
					Gprs[rd] = result;
					Cycles++;
				}
				break;
			case 0x4:
				{
					uint shift = b & 0xFF;
					if ( shift == 0 ) { result = a; }
					else if ( shift < 32 ) { FlagC = ((a >> (int)(shift - 1)) & 1) != 0; result = (uint)((int)a >> (int)shift); }
					else { FlagC = (a & 0x80000000) != 0; result = FlagC ? 0xFFFFFFFF : 0u; }
					FlagN = (result & 0x80000000) != 0; FlagZ = result == 0;
					Gprs[rd] = result;
					Cycles++;
				}
				break;
			case 0x5: result = a + b + (FlagC ? 1u : 0); SetAdcFlags( a, b, FlagC ); Gprs[rd] = result; break;
			case 0x6: result = a - b - (FlagC ? 0u : 1u); SetSbcFlags( a, b, FlagC ); Gprs[rd] = result; break;
			case 0x7:
				{
					uint shift = b & 0xFF;
					if ( shift == 0 ) { result = a; }
					else { shift &= 31; if ( shift == 0 ) { FlagC = (a & 0x80000000) != 0; result = a; } else { result = Ror( a, (int)shift ); FlagC = (result & 0x80000000) != 0; } }
					FlagN = (result & 0x80000000) != 0; FlagZ = result == 0;
					Gprs[rd] = result;
					Cycles++;
				}
				break;
			case 0x8: result = a & b; SetLogicFlags( result, FlagC ); break;
			case 0x9: result = 0 - b; SetSubFlags( 0, b, result ); Gprs[rd] = result; break;
			case 0xA: result = a - b; SetSubFlags( a, b, result ); break;
			case 0xB: result = a + b; SetAddFlags( a, b, result ); break;
			case 0xC: result = a | b; SetLogicFlags( result, FlagC ); Gprs[rd] = result; break;
			case 0xD:
				result = a * b;
				FlagN = (result & 0x80000000) != 0;
				FlagZ = result == 0;
				Gprs[rd] = result;
				Cycles += Memory.MemoryStall( MultiplyExtraCycles( a ) );
				AddNonseqCycles16();
				break;
			case 0xE: result = a & ~b; SetLogicFlags( result, FlagC ); Gprs[rd] = result; break;
			case 0xF: result = ~b; SetLogicFlags( result, FlagC ); Gprs[rd] = result; break;
		}
	}

	private void ThumbHiRegBx( uint opcode )
	{
		uint op = (opcode >> 8) & 3;
		uint rd = (opcode & 7) | ((opcode >> 4) & 8);
		uint rm = (opcode >> 3) & 0xF;

		switch ( op )
		{
			case 0:
				Gprs[rd] += Gprs[rm];
				if ( rd == 15 ) _prefetchFlushed = true;
				break;
			case 1:
				{
					uint result = Gprs[rd] - Gprs[rm];
					SetSubFlags( Gprs[rd], Gprs[rm], result );
				}
				break;
			case 2:
				Gprs[rd] = Gprs[rm];
				if ( rd == 15 ) _prefetchFlushed = true;
				break;
			case 3:
				if ( (opcode & 0x0080) != 0 )
				{
					RaiseUndefined( opcode );
					break;
				}

				ThumbMode = (Gprs[rm] & 1) != 0;
				Gprs[15] = Gprs[rm] & ~1u;
				_prefetchFlushed = true;
				break;
		}
	}

	private void ThumbPcRelLoad( uint opcode )
	{
		uint rd = (opcode >> 8) & 7;
		uint offset = (opcode & 0xFF) << 2;
		Gprs[rd] = Load32( (Gprs[15] & ~3u) + offset );
		AddNonseqCycles16();
	}

	private void ThumbLoadStoreReg( uint opcode )
	{
		uint rd = opcode & 7;
		uint rn = (opcode >> 3) & 7;
		uint rm = (opcode >> 6) & 7;
		uint addr = Gprs[rn] + Gprs[rm];

		switch ( (opcode >> 9) & 7 )
		{
			case 0: Store32( addr, Gprs[rd] ); break;
			case 1: Store16( addr, (ushort)Gprs[rd] ); break;
			case 2: Store8( addr, (byte)Gprs[rd] ); break;
			case 3: Gprs[rd] = (uint)(sbyte)Load8( addr ); break;
			case 4: Gprs[rd] = Load32( addr ); break;
			case 5: Gprs[rd] = Load16( addr ); break;
			case 6: Gprs[rd] = Load8( addr ); break;
			case 7: Gprs[rd] = Load16Signed( addr ); break;
		}
		AddNonseqCycles16();
	}

	private void ThumbLoadStoreImm( uint opcode )
	{
		uint rd = opcode & 7;
		uint rn = (opcode >> 3) & 7;
		uint offset = (opcode >> 6) & 0x1F;
		uint addr = Gprs[rn];

		switch ( opcode >> 11 )
		{
			case 0xC: Store32( addr + offset * 4, Gprs[rd] ); break;
			case 0xD: Gprs[rd] = Load32( addr + offset * 4 ); break;
			case 0xE: Store8( addr + offset, (byte)Gprs[rd] ); break;
			case 0xF: Gprs[rd] = Load8( addr + offset ); break;
			case 0x10: Store16( addr + offset * 2, (ushort)Gprs[rd] ); break;
			case 0x11: Gprs[rd] = Load16( addr + offset * 2 ); break;
		}
		AddNonseqCycles16();
	}

	private void ThumbSpRelLoadStore( uint opcode )
	{
		uint rd = (opcode >> 8) & 7;
		uint addr = Gprs[13] + ((opcode & 0xFF) << 2);

		if ( (opcode & 0x0800) != 0 )
			Gprs[rd] = Load32( addr );
		else
			Store32( addr, Gprs[rd] );
		AddNonseqCycles16();
	}

	private void ThumbLoadAddress( uint opcode )
	{
		uint rd = (opcode >> 8) & 7;
		uint offset = (opcode & 0xFF) << 2;
		bool useSP = ((opcode >> 11) & 1) != 0;

		if ( useSP )
			Gprs[rd] = Gprs[13] + offset;
		else
			Gprs[rd] = (Gprs[15] & ~3u) + offset;
	}

	private void ThumbSpOffset( uint opcode )
	{
		uint offset = (opcode & 0x7F) << 2;
		if ( (opcode & 0x80) != 0 )
			Gprs[13] -= offset;
		else
			Gprs[13] += offset;
	}

	private void ThumbPushPop( uint opcode )
	{
		bool isLoad = (opcode & 0x0800) != 0;
		bool extraReg = (opcode & 0x0100) != 0;
		uint regList = opcode & 0xFF;

		if ( !isLoad )
		{
			if ( extraReg )
				regList |= 1 << 14;
			uint address = StoreMultiple( Gprs[13], regList, true, true );
			AddNonseqCycles16();
			Gprs[13] = address;
			return;
		}

		if ( extraReg )
			regList |= 1 << 15;
		uint end = LoadMultiple( Gprs[13], regList, false, false );
		AddNonseqCycles16();
		Gprs[13] = end;
		_prefetchFlushed = extraReg;
	}

	private void ThumbBlockTransfer( uint opcode )
	{
		uint rn = (opcode >> 8) & 7;
		uint regList = opcode & 0xFF;

		if ( (opcode & 0x0800) == 0 )
		{
			uint address = StoreMultiple( Gprs[rn], regList, false, false );
			AddNonseqCycles16();
			Gprs[rn] = address;
			return;
		}

		uint end = LoadMultiple( Gprs[rn], regList, false, false );
		AddNonseqCycles16();
		_prefetchFlushed = regList == 0;
		if ( (regList & (1u << (int)rn)) == 0 )
			Gprs[rn] = end;
	}

	private void ThumbCondBranch( uint opcode )
	{
		uint cond = (opcode >> 8) & 0xF;
		if ( !CheckCondition( cond ) ) return;

		int offset = (sbyte)(opcode & 0xFF);
		offset <<= 1;
		Gprs[15] = (uint)(Gprs[15] + offset);
		_prefetchFlushed = true;
	}

	private void ThumbBranch( uint opcode )
	{
		int offset = (int)(opcode & 0x7FF);
		if ( (offset & 0x400) != 0 ) offset |= unchecked((int)0xFFFFF800);
		offset <<= 1;
		Gprs[15] = (uint)(Gprs[15] + offset);
		_prefetchFlushed = true;
	}

	private void ThumbBranchLink( uint opcode )
	{
		bool isSecond = ((opcode >> 11) & 1) != 0;

		if ( !isSecond )
		{
			int offset = (int)(opcode & 0x7FF);
			if ( (offset & 0x400) != 0 ) offset |= unchecked((int)0xFFFFF800);
			Gprs[14] = (uint)(Gprs[15] + (offset << 12));
		}
		else
		{
			uint temp = Gprs[14] + ((opcode & 0x7FF) << 1);
			Gprs[14] = (Gprs[15] - 2) | 1;
			Gprs[15] = temp;
			_prefetchFlushed = true;
		}
	}

	private void ThumbSwi( uint opcode )
	{
		uint comment = opcode & 0xFF;
		if ( Gba.Bios.HandleSwi( comment ) )
			return;

		RaiseSwi();
	}
}
