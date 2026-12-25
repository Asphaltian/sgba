using System.Text;

namespace Emulotl.Nds;

public sealed class JitCompiler
{
	private readonly NDS NDS;
	private readonly List<JitOp> _ops = new();
	private readonly List<JitLink> _targets = new();

	private ARM _cpu;
	private JitBlock _block;
	private int _index;
	private uint _addr;

	public JitCompiler( NDS nds ) => NDS = nds;

	private bool Arm9 => _block.Num == 0;
	private uint PC => _addr + (_block.Thumb ? 4u : 8u);

	public JitBlock Decode( ARM cpu, uint addr, bool thumb, Func<uint, bool> taken )
	{
		if ( !Locate( cpu, addr, out MemRegion region, out JitMemory code ) )
			return null;

		int size = thumb ? 2 : 4;
		int available = (int)((region.Mask + 1 - (addr & region.Mask)) / (uint)size) - JitBlock.Lookahead;
		int limit = Math.Min( JitBlock.MaxLength, available );
		if ( limit < 1 )
			return null;

		_cpu = cpu;
		_block = new JitBlock
		{
			Num = cpu.Num,
			StartAddr = addr,
			Thumb = thumb,
			CodeTiming = cpu.RegionCodeCycles,
			Code = code,
			Mem = region.Mem,
			CodeOffset = region.Offset + (addr & region.Mask),
		};

		uint[] instrs = new uint[limit + JitBlock.Lookahead];
		for ( int i = 0; i < instrs.Length; i++ )
		{
			uint offset = _block.CodeOffset + (uint)(i * size);
			instrs[i] = thumb ? NDS.Read16( region.Mem, offset ) : NDS.Read32( region.Mem, offset );
		}

		_block.Length = Measure( instrs, limit, size, taken );
		_block.Instrs = instrs[..(_block.Length + JitBlock.Lookahead)];

		_ops.Clear();
		_targets.Clear();

		for ( _index = 0; _index < _block.Length; _index++ )
		{
			_addr = _block.AddrOf( _index );
			if ( thumb ) DecodeThumb( _block.Instrs[_index] & 0xFFFF );
			else DecodeARM( _block.Instrs[_index] );
		}

		_block.Links = _targets.ToArray();
		_block.Next = new JitLink { Addr = _block.AddrOf( _block.Length ), Thumb = thumb, CodeTiming = _block.CodeTiming };
		_block.Ops = _ops.ToArray();
		return _block;
	}

	private bool Locate( ARM cpu, uint addr, out MemRegion region, out JitMemory code )
	{
		region = default;
		code = null;

		if ( cpu is ARMv5 arm9 )
		{
			if ( addr < arm9.ITCMSize )
			{
				region = new MemRegion { Mem = arm9.ITCM, Offset = 0, Mask = NdsConstants.Arm9ItcmSize - 1 };
				code = NDS.JIT.ITCM;
				return addr + JitBlock.MaxLength * 4 < arm9.ITCMSize;
			}

			NDS.GetARM9CodeMem( addr, ref region );
		}
		else
		{
			NDS.GetARM7CodeMem( addr, ref region );
		}

		if ( region.Mem == NDS.MainRAM ) code = NDS.JIT.MainRAM;
		else if ( region.Mem == NDS.SharedWRAM ) code = NDS.JIT.SharedWRAM;
		else if ( region.Mem == NDS.ARM7WRAM ) code = NDS.JIT.ARM7WRAM;

		return region.Mem != null;
	}

	public bool StillMapped( JitBlock block )
	{
		ARM cpu = block.Num == 0 ? NDS.ARM9 : NDS.ARM7;
		return Locate( cpu, block.StartAddr, out MemRegion region, out JitMemory code )
			&& region.Mem == block.Mem && code == block.Code && region.Offset + (block.StartAddr & region.Mask) == block.CodeOffset;
	}

	private int Measure( uint[] instrs, int limit, int size, Func<uint, bool> taken )
	{
		int furthest = 0;
		for ( int i = 0; i < limit; i++ )
		{
			uint addr = _block.StartAddr + (uint)(i * size);
			if ( i > 0 && taken( addr ) )
				return i;

			uint instr = instrs[i];
			bool ends;
			int target = -1;
			if ( _block.Thumb )
			{
				ends = (instr & 0xF800) == 0xE000 || (instr & 0xFF80) == 0x4700 || (instr & 0xFF00) == 0xBD00 || (instr & 0xFF87) == 0x4687;
				if ( (instr & 0xF800) == 0xE000 )
					target = i + 2 + ((int)((instr & 0x7FF) << 21) >> 21);
				else if ( (instr & 0xF000) == 0xD000 && (instr & 0x0F00) < 0x0E00 )
					target = i + 2 + (sbyte)instr;
			}
			else
			{
				ends = (instr >> 28) == 0xE && EndsBlock( instr );
				if ( (instr & 0x0F000000) == 0x0A000000 && (instr >> 28) != 0xF )
					target = i + 2 + ((int)(instr << 8) >> 8);
			}

			if ( target < limit && target > furthest )
				furthest = target;
			if ( ends && furthest <= i )
				return i + 1;
		}

		return limit;
	}

	private static bool EndsBlock( uint instr )
	{
		uint kind = instr & 0x0E000000;
		bool writesPC = (instr & 0x0000F000) == 0x0000F000;

		if ( (instr & 0x0F000000) == 0x0A000000 || (instr & 0x0FFFFFF0) == 0x012FFF10 ) return true;
		if ( kind == 0x08000000 ) return (instr & 0x00108000) == 0x00108000;
		if ( (instr & 0x0C000000) == 0x04000000 ) return writesPC && (instr & 0x00100000) != 0;
		if ( kind == 0x00000000 && (instr & 0x90) == 0x90 ) return false;
		return (instr & 0x0C000000) == 0 && writesPC && (instr & 0x01800000) != 0x01000000;
	}

	private void Emit( string step, ulong a, ulong b )
	{
		a |= (uint)_index;
		if ( !Arm9 ) a |= JitSteps.Arm7;
		_ops.Add( new JitOp( step, a, b ) );
	}

	public static Func<ARM, long, long> Load( JitOp[] ops )
	{
		StringBuilder json = new();
		json.Append( "{\"__version\":9,\"__guid\":\"" ).Append( Guid.NewGuid() );
		json.Append( "\",\"__changeId\":1,\"Variables\":[],\"Nodes\":[{\"Id\":0,\"Type\":\"input\"},{\"Id\":1,\"Type\":\"output\"}" );
		for ( int i = 0; i < ops.Length; i++ )
			json.Append( ",{\"Id\":" ).Append( i + 2 ).Append( ",\"Type\":\"nds.jit." ).Append( ops[i].Step ).Append( "\"}" );

		json.Append( "],\"Links\":[" );
		for ( int i = 0; i < ops.Length; i++ )
		{
			AppendLink( json, i == 0 ? 0 : i + 1, i == 0 ? "arg2" : "_result", i + 2, "s" );
			AppendLink( json, 0, "arg1", i + 2, "cpu" );
			AppendValue( json, ops[i].A, i + 2, "a" );
			AppendValue( json, ops[i].B, i + 2, "b" );
		}

		AppendLink( json, 0, "_signal", 1, "_signal" );
		AppendLink( json, ops.Length + 1, "_result", 1, "_result" );
		json.Length--;
		json.Append( "]}" );
		return Json.Deserialize<Func<ARM, long, long>>( json.ToString() );
	}

	private static void AppendLink( StringBuilder json, int src, string srcName, int dst, string dstName )
		=> json.Append( "{\"SrcId\":" ).Append( src ).Append( ",\"SrcName\":\"" ).Append( srcName )
			.Append( "\",\"DstId\":" ).Append( dst ).Append( ",\"DstName\":\"" ).Append( dstName ).Append( "\"}," );

	private static void AppendValue( StringBuilder json, ulong value, int dst, string dstName )
		=> json.Append( "{\"Value\":" ).Append( value ).Append( ",\"DstId\":" ).Append( dst ).Append( ",\"DstName\":\"" ).Append( dstName ).Append( "\"}," );

	private ulong CyclesC()
	{
		int cycles;
		if ( _cpu is ARMv5 cpu ) cycles = (PC & 0x2) != 0 ? 0 : cpu.FetchCycles( PC, false, _block.CodeTiming );
		else cycles = NDS.ARM7MemTimings[_block.StartAddr >> 15, _block.Thumb ? 1 : 3];
		return (ulong)cycles << JitSteps.CyclesShift;
	}

	private ulong CyclesCI( int numI )
	{
		int cycles;
		if ( Arm9 ) cycles = (int)(CyclesC() >> JitSteps.CyclesShift);
		else cycles = NDS.ARM7MemTimings[_block.StartAddr >> 15, _block.Thumb ? 0 : 2];
		return (ulong)(cycles + numI) << JitSteps.CyclesShift;
	}

	private void EmitInterpret() => Emit( "interpret", 0, 0 );

	private void EmitCall( uint instr ) => Emit( "call", CyclesC(), instr | ((ulong)PC << 32) );

	private void EmitBranch( uint target, bool thumb, ulong flags, ulong b )
	{
		int cycles;
		int timing = 0;
		if ( _cpu is ARMv5 cpu )
		{
			if ( (cpu.PU_PrivMap[target >> 12] & 0x04) == 0 )
			{
				EmitInterpret();
				return;
			}
			if ( (cpu.PU_UserMap[target >> 12] & 0x04) == 0 )
				_block.PrivilegedOnly = true;

			timing = cpu.MemTimings[(target >> 12) << 2];
			cycles = cpu.JumpCycles( target, thumb, timing );
		}
		else
		{
			int t = thumb ? 0 : 2;
			cycles = NDS.ARM7MemTimings[target >> 15, t] + NDS.ARM7MemTimings[target >> 15, t + 1];
		}

		int next;
		uint offset = target - _block.StartAddr;
		if ( thumb == _block.Thumb && timing == _block.CodeTiming && offset < (uint)_block.Length << _block.Shift && (Arm9 || target >> 15 == _block.StartAddr >> 15) )
		{
			next = (int)(offset >> _block.Shift);
		}
		else
		{
			next = JitSteps.LinkBase + _targets.Count;
			_targets.Add( new JitLink { Addr = target, Thumb = thumb, CodeTiming = timing } );
		}

		Emit( "b", flags | ((ulong)cycles << JitSteps.CyclesShift) | ((ulong)next << JitSteps.TargetShift), b );
	}

	private static ulong Rd( uint r ) => (ulong)r << JitSteps.RdShift;
	private static ulong Rn( uint r ) => (ulong)r << JitSteps.RnShift;
	private static ulong Rm( uint r ) => (ulong)r << JitSteps.RmShift;
	private static ulong Amount( uint n ) => (ulong)n << JitSteps.AmountShift;

	private static ulong ShiftedByImm( uint rm, uint mode, uint amount )
	{
		if ( mode == 0 && amount == 0 ) return JitSteps.Register | Rm( rm );
		if ( amount == 0 ) return JitSteps.Shifter | Rm( rm ) | Amount( mode << 5 );
		return mode switch
		{
			0 => JitSteps.Lsl | Rm( rm ) | Amount( amount ),
			1 => JitSteps.Lsr | Rm( rm ) | Amount( amount ),
			2 => JitSteps.Asr | Rm( rm ) | Amount( amount ),
			_ => JitSteps.Shifter | Rm( rm ) | Amount( (mode << 5) | amount ),
		};
	}

	private static ulong ShiftedByReg( uint rm, uint mode, uint rs ) => JitSteps.Shifter | Rm( rm ) | Amount( 0x80 | (mode << 5) | rs );

	private void DecodeARM( uint instr )
	{
		uint cond = instr >> 28;
		if ( cond == 0xF )
		{
			if ( Arm9 && (instr & 0xFE000000) == 0xFA000000 )
			{
				uint offset = (uint)((int)(instr << 8) >> 6) + ((instr & 0x01000000) != 0 ? 2u : 0u);
				EmitBranch( PC + offset, true, JitSteps.Link, PC - 4 );
			}
			else
			{
				Emit( "skip", CyclesC(), 0 );
			}
			return;
		}

		if ( cond != 0xE )
			Emit( "if", CyclesC(), ARM.ConditionTable[cond] );

		switch ( (instr >> 25) & 7 )
		{
			case 0: DecodeRegisterForms( instr ); break;
			case 1:
				if ( (instr & 0x01900000) == 0x01000000 ) DecodeStatusWrite( instr, JitSteps.Immediate, ARM.ROR( instr & 0xFF, (instr >> 7) & 0x1E ) );
				else DecodeAlu( instr, JitSteps.Immediate, ARM.ROR( instr & 0xFF, (instr >> 7) & 0x1E ), (instr & 0xF00) != 0, 0 );
				break;
			case 2: DecodeTransfer( instr, JitSteps.Immediate, instr & 0xFFF ); break;
			case 3:
				if ( (instr & 0x10) != 0 || (instr & 0xF) == 15 ) EmitInterpret();
				else DecodeTransfer( instr, ShiftedByImm( instr & 0xF, (instr >> 5) & 3, (instr >> 7) & 0x1F ), 0 );
				break;
			case 4:
				DecodeMultiple( instr );
				break;
			case 5:
				EmitBranch( PC + (uint)((int)(instr << 8) >> 6), false, (instr & 0x01000000) != 0 ? JitSteps.Link : 0, PC - 4 );
				break;
			case 7:
				if ( (instr & 0x01000010) == 0x10 && ((instr >> 12) & 0xF) != 15 ) EmitCall( instr );
				else EmitInterpret();
				break;
			default: EmitInterpret(); break;
		}
	}

	private void DecodeStatusWrite( uint instr, ulong operand, uint imm )
	{
		if ( (instr & 0x00600000) != 0x00200000 )
		{
			EmitInterpret();
			return;
		}

		uint mask = 0;
		if ( (instr & (1 << 16)) != 0 ) mask |= 0x000000DF;
		if ( (instr & (1 << 17)) != 0 ) mask |= 0x0000FF00;
		if ( (instr & (1 << 18)) != 0 ) mask |= 0x00FF0000;
		if ( (instr & (1 << 19)) != 0 ) mask |= 0xFF000000;
		Emit( "msr", operand | CyclesC(), mask | ((ulong)imm << 32) );
	}

	private void DecodeRegisterForms( uint instr )
	{
		uint rn = (instr >> 16) & 0xF;
		uint rd = (instr >> 12) & 0xF;
		uint rs = (instr >> 8) & 0xF;
		uint rm = instr & 0xF;

		if ( (instr & 0x90) == 0x90 )
		{
			if ( rn == 15 && (instr & 0x60) == 0 || rd == 15 || rm == 15 && (instr & 0x00400000) == 0 )
				EmitInterpret();
			else if ( (instr & 0x60) != 0 )
				DecodeHalfword( instr );
			else if ( (instr & 0x01000000) != 0 )
				EmitCall( instr );
			else if ( !Arm9 || rs == 15 || rm == 15 )
				EmitCall( instr );
			else
				DecodeMultiply( instr, rn, rd, rs, rm );
			return;
		}

		if ( (instr & 0x0FF000D0) == 0x01200010 && rm != 15 )
		{
			Emit( "bx", Rm( rm ) | ((instr & 0x20) != 0 ? JitSteps.Link : 0), PC - 4 );
			return;
		}

		if ( (instr & 0x01900000) == 0x01000000 )
		{
			bool status = (instr & 0x00B000F0) == 0;
			bool count = (instr & 0x006000F0) == 0x00600010;
			bool math = (instr & 0x90) == 0x80 || (instr & 0xF0) == 0x50;
			if ( (instr & 0x002000F0) == 0x00200000 && rm != 15 ) DecodeStatusWrite( instr, JitSteps.Register | Rm( rm ), 0 );
			else if ( rd != 15 && status && (instr & 0x00400000) == 0 ) Emit( "mrs", Rd( rd ) | CyclesC(), 0 );
			else if ( rd != 15 && (status || count || math && rn != 15) ) EmitCall( instr );
			else EmitInterpret();
			return;
		}

		uint mode = (instr >> 5) & 3;
		if ( (instr & 0x10) != 0 )
		{
			if ( rn == 15 || rm == 15 || rs == 15 ) EmitInterpret();
			else DecodeAlu( instr, ShiftedByReg( rm, mode, rs ), 0, true, 1 );
			return;
		}

		uint amount = (instr >> 7) & 0x1F;
		if ( rm != 15 ) DecodeAlu( instr, ShiftedByImm( rm, mode, amount ), 0, mode != 0 || amount != 0, 0 );
		else if ( mode == 0 && amount == 0 ) DecodeAlu( instr, JitSteps.Immediate, PC, false, 0 );
		else EmitInterpret();
	}

	private void DecodeMultiple( uint instr )
	{
		uint rn = (instr >> 16) & 0xF;
		uint list = instr & 0xFFFF;
		bool load = (instr & 0x00100000) != 0;
		bool writeBack = (instr & 0x00200000) != 0;
		bool user = (instr & 0x00400000) != 0;
		bool listed = (list & (1u << (int)rn)) != 0;

		if ( rn == 15 || load && user && (list & 0x8000) != 0 )
		{
			EmitInterpret();
			return;
		}

		bool simple = load ? !user && list != 0 : !user && list != 0 && !listed && (list & 0x8000) == 0;
		if ( !simple )
		{
			if ( load && (list & 0x8000) != 0 ) EmitInterpret();
			else EmitCall( instr );
			return;
		}

		if ( load && listed && writeBack )
			writeBack = Arm9 && ((list & ~(1u << (int)rn)) == 0 || (list & ~((2u << (int)rn) - 1)) != 0);

		ulong a = Rn( rn ) | ((ulong)list << JitSteps.ListShift) | CyclesC();
		if ( (instr & 0x01000000) != 0 ) a |= JitSteps.PreIndex;
		if ( (instr & 0x00800000) == 0 ) a |= JitSteps.Subtract;
		if ( writeBack ) a |= JitSteps.WriteBack;
		Emit( load ? "ldm" : "stm", a, instr | ((ulong)PC << 32) );
	}

	private void EmitThumbMultiple( bool load, uint instr, uint rn, uint list, ulong flags )
	{
		ulong a = Rn( rn ) | ((ulong)list << JitSteps.ListShift) | flags | CyclesC();
		Emit( load ? "ldm" : "stm", a, instr | ((ulong)PC << 32) );
	}

	private void DecodeMultiply( uint instr, uint rn, uint rd, uint rs, uint rm )
	{
		bool setFlags = (instr & 0x00100000) != 0;
		ulong a = Rd( rn ) | Rn( rd ) | Rm( rm ) | Amount( rs ) | CyclesCI( setFlags ? 3 : 1 );
		if ( setFlags ) a |= JitSteps.SetFlags;
		if ( (instr & 0x00200000) != 0 ) a |= JitSteps.Accumulate;
		if ( (instr & 0x00400000) != 0 ) a |= JitSteps.SignExtend;

		if ( (instr & 0x00800000) != 0 ) Emit( "mull", a, 0 );
		else if ( (instr & 0x00400000) != 0 ) EmitInterpret();
		else Emit( "mul", a, 0 );
	}

	private void DecodeAlu( uint instr, ulong operand, uint imm, bool shifts, int numI )
	{
		uint op = (instr >> 21) & 0xF;
		uint rn = (instr >> 16) & 0xF;
		uint rd = (instr >> 12) & 0xF;
		bool setFlags = (instr & 0x00100000) != 0;
		bool test = op is >= 8 and <= 11;
		bool logical = op is 0 or 1 or 8 or 9 or >= 12;
		bool unary = op is 13 or 15;

		if ( rd == 15 && !test )
		{
			EmitInterpret();
			return;
		}

		if ( rn == 15 && !unary )
		{
			if ( setFlags || operand != JitSteps.Immediate || op is not (2 or 4) )
				EmitInterpret();
			else
				Emit( "mov", Rd( rd ) | CyclesC(), op == 4 ? PC + imm : PC - imm );
			return;
		}

		ulong a = operand | Rd( rd ) | Rn( rn ) | (numI != 0 ? CyclesCI( numI ) : CyclesC());
		if ( setFlags ) a |= JitSteps.SetFlags;
		if ( test ) a |= JitSteps.NoWrite;
		if ( setFlags && logical && shifts ) a |= JitSteps.Carry;
		if ( op is 6 or 14 or 15 ) a |= JitSteps.Invert;

		switch ( op )
		{
			case 0: case 8: case 14: Emit( "and", a, imm ); break;
			case 1: case 9: Emit( "eor", a, imm ); break;
			case 2: case 10: Emit( "sub", a, imm ); break;
			case 3: Emit( "rsb", a, imm ); break;
			case 4: case 11: Emit( "add", a, imm ); break;
			case 5: case 6: Emit( "adc", a, imm ); break;
			case 12: Emit( "orr", a, imm ); break;
			case 13: case 15: Emit( "mov", a, imm ); break;
			default: EmitInterpret(); break;
		}
	}

	private void DecodeTransfer( uint instr, ulong operand, uint imm )
	{
		uint rn = (instr >> 16) & 0xF;
		uint rd = (instr >> 12) & 0xF;
		bool load = (instr & 0x00100000) != 0;
		bool isByte = (instr & 0x00400000) != 0;
		bool up = (instr & 0x00800000) != 0;
		bool pre = (instr & 0x01000000) != 0;
		bool writeBack = !pre || (instr & 0x00200000) != 0;

		if ( !up ) imm = 0u - imm;

		if ( rd == 15 )
		{
			EmitInterpret();
			return;
		}

		ulong a = operand | Rd( rd ) | Rn( rn ) | CyclesC();
		if ( pre ) a |= JitSteps.PreIndex;
		if ( writeBack ) a |= JitSteps.WriteBack;
		if ( !up ) a |= JitSteps.Subtract;
		if ( load && !isByte ) a |= JitSteps.Rotate;

		if ( rn == 15 )
		{
			if ( writeBack || !load || isByte || operand != JitSteps.Immediate )
				EmitInterpret();
			else
				Emit( "ldr", a | JitSteps.Absolute, PC + imm );
			return;
		}

		Emit( load ? (isByte ? "ldrb" : "ldr") : (isByte ? "strb" : "str"), a, imm );
	}

	private void DecodeHalfword( uint instr )
	{
		uint rn = (instr >> 16) & 0xF;
		uint rd = (instr >> 12) & 0xF;
		uint kind = (instr >> 5) & 3;
		bool load = (instr & 0x00100000) != 0;
		bool up = (instr & 0x00800000) != 0;
		bool pre = (instr & 0x01000000) != 0;
		bool immediate = (instr & 0x00400000) != 0;

		if ( rn == 15 )
		{
			EmitInterpret();
			return;
		}

		if ( !load && kind != 1 )
		{
			if ( rd >= 14 ) EmitInterpret();
			else EmitCall( instr );
			return;
		}

		uint imm = (instr & 0xF) | ((instr >> 4) & 0xF0);
		if ( !up ) imm = 0u - imm;

		ulong a = Rd( rd ) | Rn( rn ) | CyclesC();
		if ( !immediate ) a |= JitSteps.Register | Rm( instr & 0xF );
		if ( pre ) a |= JitSteps.PreIndex;
		if ( !pre || (instr & 0x00200000) != 0 ) a |= JitSteps.WriteBack;
		if ( !up ) a |= JitSteps.Subtract;
		if ( kind != 1 ) a |= JitSteps.SignExtend;

		if ( !load ) Emit( "strh", a, imm );
		else Emit( kind == 2 ? "ldrb" : "ldrh", a, imm );
	}

	private void DecodeThumb( uint instr )
	{
		uint rd = instr & 7;
		uint rs = (instr >> 3) & 7;
		uint rn = (instr >> 6) & 7;
		uint wide = (instr >> 8) & 7;
		uint imm8 = instr & 0xFF;

		switch ( instr >> 11 )
		{
			case 0: case 1: case 2:
			{
				uint amount = (instr >> 6) & 0x1F;
				ulong a = ShiftedByImm( rs, instr >> 11, amount ) | Rd( rd ) | JitSteps.SetFlags | CyclesC();
				if ( instr >> 11 != 0 || amount != 0 ) a |= JitSteps.Carry;
				Emit( "mov", a, 0 );
				break;
			}
			case 3:
				bool isImmediate = (instr & 0x400) != 0;
				Emit( (instr & 0x200) != 0 ? "sub" : "add",
					(isImmediate ? JitSteps.Immediate : JitSteps.Register | Rm( rn )) | Rd( rd ) | Rn( rs ) | JitSteps.SetFlags | CyclesC(), isImmediate ? rn : 0 );
				break;
			case 4: Emit( "mov", Rd( wide ) | JitSteps.SetFlags | CyclesC(), imm8 ); break;
			case 5: Emit( "sub", Rn( wide ) | JitSteps.NoWrite | JitSteps.SetFlags | CyclesC(), imm8 ); break;
			case 6: Emit( "add", Rd( wide ) | Rn( wide ) | JitSteps.SetFlags | CyclesC(), imm8 ); break;
			case 7: Emit( "sub", Rd( wide ) | Rn( wide ) | JitSteps.SetFlags | CyclesC(), imm8 ); break;
			case 8:
				if ( (instr & 0x400) == 0 ) DecodeThumbAlu( (instr >> 6) & 0xF, rd, rs, instr );
				else DecodeThumbHighRegs( instr );
				break;
			case 9:
				Emit( "ldr", Rd( wide ) | JitSteps.Absolute | JitSteps.PreIndex | CyclesC(), (PC & ~2u) + (imm8 << 2) );
				break;
			case 10: case 11:
			{
				ulong a = JitSteps.Register | Rm( rn ) | Rn( rs ) | Rd( rd ) | JitSteps.PreIndex | CyclesC();
				switch ( (instr >> 9) & 7 )
				{
					case 0: Emit( "str", a, 0 ); break;
					case 1: Emit( "strh", a, 0 ); break;
					case 2: Emit( "strb", a, 0 ); break;
					case 3: Emit( "ldrb", a | JitSteps.SignExtend, 0 ); break;
					case 4: Emit( "ldr", a | JitSteps.Rotate, 0 ); break;
					case 5: Emit( "ldrh", a, 0 ); break;
					case 6: Emit( "ldrb", a, 0 ); break;
					case 7: Emit( "ldrh", a | JitSteps.SignExtend, 0 ); break;
				}
				break;
			}
			case 12: EmitThumbTransfer( "str", rd, rs, (instr >> 4) & 0x7C, 0 ); break;
			case 13: EmitThumbTransfer( "ldr", rd, rs, (instr >> 4) & 0x7C, JitSteps.Rotate ); break;
			case 14: EmitThumbTransfer( "strb", rd, rs, (instr >> 6) & 0x1F, 0 ); break;
			case 15: EmitThumbTransfer( "ldrb", rd, rs, (instr >> 6) & 0x1F, 0 ); break;
			case 16: EmitThumbTransfer( "strh", rd, rs, (instr >> 5) & 0x3E, 0 ); break;
			case 17: EmitThumbTransfer( "ldrh", rd, rs, (instr >> 5) & 0x3E, 0 ); break;
			case 18: EmitThumbTransfer( "str", wide, 13, imm8 << 2, 0 ); break;
			case 19: EmitThumbTransfer( "ldr", wide, 13, imm8 << 2, 0 ); break;
			case 20: Emit( "mov", Rd( wide ) | CyclesC(), (PC & ~2u) + (imm8 << 2) ); break;
			case 21: Emit( "add", Rd( wide ) | Rn( 13 ) | CyclesC(), imm8 << 2 ); break;
			case 22: case 23:
				if ( (instr & 0xFF00) == 0xB000 )
					Emit( (instr & 0x80) != 0 ? "sub" : "add", Rd( 13 ) | Rn( 13 ) | CyclesC(), (instr & 0x7F) << 2 );
				else if ( (instr & 0xFE00) == 0xB400 && (instr & 0x1FF) != 0 )
					EmitThumbMultiple( false, instr, 13, imm8 | ((instr & 0x100) << 6), JitSteps.Subtract | JitSteps.PreIndex | JitSteps.WriteBack );
				else if ( (instr & 0xFE00) == 0xBC00 && (instr & 0x1FF) != 0 )
					EmitThumbMultiple( true, instr, 13, imm8 | ((instr & 0x100) << 7), JitSteps.WriteBack | JitSteps.Accumulate );
				else
					EmitInterpret();
				break;
			case 24:
				if ( imm8 == 0 || (imm8 & (1u << (int)wide)) != 0 ) EmitCall( instr );
				else EmitThumbMultiple( false, instr, wide, imm8, JitSteps.WriteBack );
				break;
			case 25:
				if ( imm8 == 0 ) EmitCall( instr );
				else EmitThumbMultiple( true, instr, wide, imm8, (imm8 & (1u << (int)wide)) == 0 ? JitSteps.WriteBack : 0 );
				break;
			case 26: case 27:
			{
				uint cond = (instr >> 8) & 0xF;
				if ( cond >= 14 )
				{
					EmitInterpret();
					break;
				}
				Emit( "if", CyclesC(), ARM.ConditionTable[cond] );
				EmitBranch( PC + (uint)((sbyte)instr * 2), true, 0, 0 );
				break;
			}
			case 28: EmitBranch( PC + (uint)((int)((instr & 0x7FF) << 21) >> 20), true, 0, 0 ); break;
			case 30: Emit( "mov", Rd( 14 ) | CyclesC(), PC + (uint)((int)((instr & 0x7FF) << 21) >> 9) ); break;
			default: DecodeThumbLongBranch( instr ); break;
		}
	}

	private void EmitThumbTransfer( string step, uint rd, uint rn, uint imm, ulong flags )
		=> Emit( step, Rd( rd ) | Rn( rn ) | JitSteps.PreIndex | flags | CyclesC(), imm );

	private void DecodeThumbLongBranch( uint instr )
	{
		uint previous = _index > 0 ? _block.Instrs[_index - 1] & 0xFFFF : 0;
		bool toARM = Arm9 && (instr & 0x1000) == 0;
		if ( previous >> 11 != 30 || toARM && (instr & 1) != 0 )
		{
			EmitInterpret();
			return;
		}

		uint lr = PC - 2 + (uint)((int)((previous & 0x7FF) << 21) >> 9);
		uint target = lr + ((instr & 0x7FF) << 1);
		target &= toARM ? ~3u : ~1u;
		EmitBranch( target, !toARM, JitSteps.Link | JitSteps.CheckLink, ((PC - 2) | 1) | ((ulong)lr << 32) );
	}

	private void DecodeThumbAlu( uint op, uint rd, uint rs, uint instr )
	{
		ulong a = Rd( rd ) | Rn( rd ) | JitSteps.Register | Rm( rs ) | JitSteps.SetFlags | CyclesC();
		switch ( op )
		{
			case 0: Emit( "and", a, 0 ); break;
			case 1: Emit( "eor", a, 0 ); break;
			case 2: EmitThumbShift( rd, 0, rs ); break;
			case 3: EmitThumbShift( rd, 1, rs ); break;
			case 4: EmitThumbShift( rd, 2, rs ); break;
			case 5: Emit( "adc", a, 0 ); break;
			case 6: Emit( "adc", a | JitSteps.Invert, 0 ); break;
			case 7: EmitThumbShift( rd, 3, rs ); break;
			case 8: Emit( "and", a | JitSteps.NoWrite, 0 ); break;
			case 9: Emit( "rsb", Rd( rd ) | Rn( rs ) | JitSteps.SetFlags | CyclesC(), 0 ); break;
			case 10: Emit( "sub", a | JitSteps.NoWrite, 0 ); break;
			case 11: Emit( "add", a | JitSteps.NoWrite, 0 ); break;
			case 12: Emit( "orr", a, 0 ); break;
			case 13:
				if ( Arm9 ) Emit( "mul", Rd( rd ) | Rm( rd ) | Amount( rs ) | JitSteps.SetFlags | CyclesCI( 3 ), 0 );
				else EmitCall( instr );
				break;
			case 14: Emit( "and", a | JitSteps.Invert, 0 ); break;
			case 15: Emit( "mov", a | JitSteps.Invert, 0 ); break;
		}
	}

	private void EmitThumbShift( uint rd, uint mode, uint rs )
		=> Emit( "mov", ShiftedByReg( rd, mode, rs ) | Rd( rd ) | JitSteps.SetFlags | JitSteps.Carry | CyclesCI( 1 ), 0 );

	private void DecodeThumbHighRegs( uint instr )
	{
		uint op = (instr >> 8) & 3;
		uint rd = (instr & 7) | ((instr >> 4) & 8);
		uint rs = (instr >> 3) & 0xF;

		if ( op == 3 && rs != 15 && (Arm9 || (instr & 0x80) == 0) )
		{
			Emit( "bx", Rm( rs ) | ((instr & 0x80) != 0 ? JitSteps.Link : 0), PC - 1 );
			return;
		}

		if ( op == 3 || rd == 15 )
		{
			EmitInterpret();
			return;
		}

		ulong a = Rd( rd ) | Rn( rd ) | CyclesC() | (rs == 15 ? JitSteps.Immediate : JitSteps.Register | Rm( rs ));
		uint imm = rs == 15 ? PC : 0;
		if ( op == 0 ) Emit( "add", a, imm );
		else if ( op == 1 ) Emit( "sub", a | JitSteps.NoWrite | JitSteps.SetFlags, imm );
		else Emit( "mov", a, imm );
	}
}
