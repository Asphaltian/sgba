using System.Numerics;
using System.Runtime.CompilerServices;

namespace Emulotl.Nds;

public static class JitSteps
{
	public const int Stop = 0x100;
	public const int Pending = 0x200;
	public const int Live = 0x400;
	public const int LinkBase = 0x80;
	public const int Indirect = 0x7F;
	public const int BudgetShift = 16;

	public const int CyclesShift = 8;
	public const int TargetShift = 16;
	public const int RdShift = 16;
	public const int RnShift = 20;
	public const int RmShift = 24;
	public const int AmountShift = 32;
	public const int OperandShift = 40;
	public const int ListShift = 24;

	public const ulong Immediate = 0;
	public const ulong Register = 1UL << OperandShift;
	public const ulong Lsl = 2UL << OperandShift;
	public const ulong Lsr = 3UL << OperandShift;
	public const ulong Asr = 4UL << OperandShift;
	public const ulong Shifter = 5UL << OperandShift;
	private const ulong OperandMask = 7UL << OperandShift;

	public const ulong Arm7 = 1UL << 48;
	public const ulong SetFlags = 1UL << 49;
	public const ulong NoWrite = 1UL << 50;
	public const ulong Invert = 1UL << 51;
	public const ulong Carry = 1UL << 52;
	public const ulong Subtract = 1UL << 53;
	public const ulong Absolute = 1UL << 54;
	public const ulong PreIndex = 1UL << 55;
	public const ulong WriteBack = 1UL << 56;
	public const ulong Rotate = 1UL << 57;
	public const ulong SignExtend = 1UL << 58;
	public const ulong Accumulate = 1UL << 59;
	public const ulong Link = 1UL << 60;
	public const ulong CheckLink = 1UL << 61;

	private const uint FlagN = 0x80000000;
	private const uint FlagZ = 0x40000000;
	private const uint FlagC = 0x20000000;
	private const uint FlagV = 0x10000000;

	[MethodImpl( MethodImplOptions.AggressiveInlining )]
	private static int Index( ulong a ) => (int)(a & 0xFF);

	[MethodImpl( MethodImplOptions.AggressiveInlining )]
	private static int Cycles( ulong a ) => (int)((a >> CyclesShift) & 0xFF);

	[MethodImpl( MethodImplOptions.AggressiveInlining )]
	private static int Reg( ulong a, int shift ) => (int)((a >> shift) & 0xF);

	[MethodImpl( MethodImplOptions.AggressiveInlining )]
	private static bool At( long s, ulong a ) => ((uint)s & 0xFFFF) == (uint)(a & 0xFF);

	[MethodImpl( MethodImplOptions.AggressiveInlining )]
	private static long Finish( long s, ulong a, int next, int cycles )
	{
		s += next - Index( a ) - ((long)cycles << BudgetShift);
		return s < 1L << BudgetShift ? s | Stop : s;
	}

	[MethodImpl( MethodImplOptions.AggressiveInlining )]
	private static long Finish( long s, ulong a ) => Finish( s, a, Index( a ) + 1, Cycles( a ) );

	public static long FinishSlow( ARM cpu, int index, int cycles )
	{
		if ( cpu.StopExecution != 0 && ((cpu.StopExecution & 0xFFFF00FF) != 0 || (cpu.CPSR & 0x80) == 0) )
		{
			cpu.Cycles = cycles;
			return (index + 1) | Pending;
		}

		cpu.Cycles = 0;
		long s = cpu.Budget + index + 1 - ((long)cycles << BudgetShift);
		return s < 1L << BudgetShift ? s | Stop : s;
	}

	private static uint ShiftOperand( ARM cpu, ulong a, ref uint psr )
	{
		int rm = Reg( a, RmShift );
		uint x = cpu.R[rm];
		uint s = (uint)(a >> AmountShift) & 0x1F;
		bool byRegister = (a & (0x80UL << AmountShift)) != 0;
		if ( byRegister ) s = cpu.R[s] & 0xFF;
		int mode = (int)(a >> (AmountShift + 5)) & 3;
		ARMInterpreter.Shift( cpu, ref x, s, mode, byRegister, (a & Carry) != 0 );
		psr = cpu.CPSR;
		return x;
	}

	[MethodImpl( MethodImplOptions.AggressiveInlining )]
	private static uint Operand( ARM cpu, ulong a, ulong b, ref uint psr )
	{
		if ( (a & OperandMask) == Immediate )
		{
			if ( (a & Carry) != 0 ) psr = (psr & ~FlagC) | (((uint)b >> 31) << 29);
			return (uint)b;
		}
		if ( (a & OperandMask) == Shifter )
			return ShiftOperand( cpu, a, ref psr );

		uint x = cpu.R[Reg( a, RmShift )];
		if ( (a & OperandMask) == Register )
			return x;

		int n = (int)(a >> AmountShift) & 0x1F;
		if ( (a & OperandMask) == Lsl )
		{
			if ( (a & Carry) != 0 ) psr = (psr & ~FlagC) | (((x >> (32 - n)) & 1) << 29);
			return x << n;
		}

		if ( (a & Carry) != 0 ) psr = (psr & ~FlagC) | (((x >> (n - 1)) & 1) << 29);
		return (a & OperandMask) == Lsr ? x >> n : (uint)((int)x >> n);
	}

	[MethodImpl( MethodImplOptions.AggressiveInlining )]
	private static long FinishLogic( long s, ARM cpu, ulong a, uint res, uint psr )
	{
		if ( (a & SetFlags) != 0 )
			cpu.CPSR = (psr & ~(FlagN | FlagZ)) | (res & FlagN) | (res == 0 ? FlagZ : 0);
		if ( (a & NoWrite) == 0 )
			cpu.R[Reg( a, RdShift )] = res;
		return Finish( s, a );
	}

	[MethodImpl( MethodImplOptions.AggressiveInlining )]
	private static long FinishArithmetic( long s, ARM cpu, ulong a, uint res, uint psr, bool c, uint v )
	{
		if ( (a & SetFlags) != 0 )
			cpu.CPSR = (psr & 0x0FFFFFFF) | (res & FlagN) | (res == 0 ? FlagZ : 0) | (c ? FlagC : 0) | ((v >> 31) << 28);
		if ( (a & NoWrite) == 0 )
			cpu.R[Reg( a, RdShift )] = res;
		return Finish( s, a );
	}

	[ActionGraphNode( "nds.jit.if" ), Pure, MethodImpl( MethodImplOptions.AggressiveInlining )]
	public static long If( long s, ARM cpu, ulong a, ulong b )
	{
		if ( !At( s, a ) || (((uint)b >> (int)(cpu.CPSR >> 28)) & 1) != 0 ) return s;
		return Finish( s, a );
	}

	[ActionGraphNode( "nds.jit.skip" ), Pure, MethodImpl( MethodImplOptions.AggressiveInlining )]
	public static long Skip( long s, ARM cpu, ulong a, ulong b )
	{
		if ( !At( s, a ) ) return s;
		return Finish( s, a );
	}

	[ActionGraphNode( "nds.jit.mov" ), Pure, MethodImpl( MethodImplOptions.AggressiveInlining )]
	public static long Mov( long s, ARM cpu, ulong a, ulong b )
	{
		if ( !At( s, a ) ) return s;
		uint psr = cpu.CPSR;
		uint y = Operand( cpu, a, b, ref psr );
		return FinishLogic( s, cpu, a, (a & Invert) != 0 ? ~y : y, psr );
	}

	[ActionGraphNode( "nds.jit.and" ), Pure, MethodImpl( MethodImplOptions.AggressiveInlining )]
	public static long And( long s, ARM cpu, ulong a, ulong b )
	{
		if ( !At( s, a ) ) return s;
		uint psr = cpu.CPSR;
		uint x = cpu.R[Reg( a, RnShift )];
		uint y = Operand( cpu, a, b, ref psr );
		return FinishLogic( s, cpu, a, x & ((a & Invert) != 0 ? ~y : y), psr );
	}

	[ActionGraphNode( "nds.jit.eor" ), Pure, MethodImpl( MethodImplOptions.AggressiveInlining )]
	public static long Eor( long s, ARM cpu, ulong a, ulong b )
	{
		if ( !At( s, a ) ) return s;
		uint psr = cpu.CPSR;
		uint x = cpu.R[Reg( a, RnShift )];
		return FinishLogic( s, cpu, a, x ^ Operand( cpu, a, b, ref psr ), psr );
	}

	[ActionGraphNode( "nds.jit.orr" ), Pure, MethodImpl( MethodImplOptions.AggressiveInlining )]
	public static long Orr( long s, ARM cpu, ulong a, ulong b )
	{
		if ( !At( s, a ) ) return s;
		uint psr = cpu.CPSR;
		uint x = cpu.R[Reg( a, RnShift )];
		return FinishLogic( s, cpu, a, x | Operand( cpu, a, b, ref psr ), psr );
	}

	[ActionGraphNode( "nds.jit.add" ), Pure, MethodImpl( MethodImplOptions.AggressiveInlining )]
	public static long Add( long s, ARM cpu, ulong a, ulong b )
	{
		if ( !At( s, a ) ) return s;
		uint psr = cpu.CPSR;
		uint x = cpu.R[Reg( a, RnShift )];
		uint y = Operand( cpu, a, b, ref psr );
		uint res = x + y;
		return FinishArithmetic( s, cpu, a, res, psr, res < x, (x ^ res) & (y ^ res) );
	}

	[ActionGraphNode( "nds.jit.sub" ), Pure, MethodImpl( MethodImplOptions.AggressiveInlining )]
	public static long Sub( long s, ARM cpu, ulong a, ulong b )
	{
		if ( !At( s, a ) ) return s;
		uint psr = cpu.CPSR;
		uint x = cpu.R[Reg( a, RnShift )];
		uint y = Operand( cpu, a, b, ref psr );
		uint res = x - y;
		return FinishArithmetic( s, cpu, a, res, psr, x >= y, (x ^ y) & (x ^ res) );
	}

	[ActionGraphNode( "nds.jit.rsb" ), Pure, MethodImpl( MethodImplOptions.AggressiveInlining )]
	public static long Rsb( long s, ARM cpu, ulong a, ulong b )
	{
		if ( !At( s, a ) ) return s;
		uint psr = cpu.CPSR;
		uint x = cpu.R[Reg( a, RnShift )];
		uint y = Operand( cpu, a, b, ref psr );
		uint res = y - x;
		return FinishArithmetic( s, cpu, a, res, psr, y >= x, (y ^ x) & (y ^ res) );
	}

	[ActionGraphNode( "nds.jit.adc" ), Pure, MethodImpl( MethodImplOptions.AggressiveInlining )]
	public static long Adc( long s, ARM cpu, ulong a, ulong b )
	{
		if ( !At( s, a ) ) return s;
		uint psr = cpu.CPSR;
		uint x = cpu.R[Reg( a, RnShift )];
		uint y = Operand( cpu, a, b, ref psr );
		if ( (a & Invert) != 0 ) y = ~y;
		ulong wide = (ulong)x + y + ((psr >> 29) & 1);
		uint res = (uint)wide;
		return FinishArithmetic( s, cpu, a, res, psr, (wide >> 32) != 0, (x ^ res) & (y ^ res) );
	}

	[ActionGraphNode( "nds.jit.mul" ), Pure, MethodImpl( MethodImplOptions.AggressiveInlining )]
	public static long Mul( long s, ARM cpu, ulong a, ulong b )
	{
		if ( !At( s, a ) ) return s;
		uint res = cpu.R[Reg( a, RmShift )] * cpu.R[Reg( a, AmountShift )];
		if ( (a & Accumulate) != 0 ) res += cpu.R[Reg( a, RnShift )];
		return FinishLogic( s, cpu, a, res, cpu.CPSR );
	}

	[ActionGraphNode( "nds.jit.mull" ), Pure, MethodImpl( MethodImplOptions.AggressiveInlining )]
	public static long MulLong( long s, ARM cpu, ulong a, ulong b )
	{
		if ( !At( s, a ) ) return s;
		uint x = cpu.R[Reg( a, RmShift )];
		uint y = cpu.R[Reg( a, AmountShift )];
		ulong res = (a & SignExtend) != 0 ? (ulong)((long)(int)x * (int)y) : (ulong)x * y;
		if ( (a & Accumulate) != 0 )
			res += cpu.R[Reg( a, RnShift )] | ((ulong)cpu.R[Reg( a, RdShift )] << 32);
		cpu.R[Reg( a, RnShift )] = (uint)res;
		cpu.R[Reg( a, RdShift )] = (uint)(res >> 32);
		if ( (a & SetFlags) != 0 )
			cpu.CPSR = (cpu.CPSR & ~(FlagN | FlagZ)) | ((uint)(res >> 32) & FlagN) | (res == 0 ? FlagZ : 0);
		return Finish( s, a );
	}

	[ActionGraphNode( "nds.jit.b" ), Pure, MethodImpl( MethodImplOptions.AggressiveInlining )]
	public static long Branch( long s, ARM cpu, ulong a, ulong b )
	{
		if ( !At( s, a ) ) return s;
		if ( (a & CheckLink) != 0 && cpu.R[14] != (uint)(b >> 32) ) return cpu.NDS.JIT.Interpret( cpu, s );
		if ( (a & Link) != 0 ) cpu.R[14] = (uint)b;
		return Finish( s, a, (int)(a >> TargetShift) & 0xFF, Cycles( a ) );
	}

	[MethodImpl( MethodImplOptions.AggressiveInlining )]
	private static uint Offset( ARM cpu, ulong a, ulong b )
	{
		if ( (a & OperandMask) == Immediate ) return (uint)b;
		uint psr = 0;
		uint offset = Operand( cpu, a, b, ref psr );
		return (a & Subtract) != 0 ? 0u - offset : offset;
	}

	[MethodImpl( MethodImplOptions.AggressiveInlining )]
	private static int DataCycles9( ulong a, int numD )
	{
		int numC = Cycles( a );
		return Math.Max( numC + numD - 6, Math.Max( numC, numD ) );
	}

	[MethodImpl( MethodImplOptions.AggressiveInlining )]
	private static long FinishLoad( long s, ARM cpu, ulong a, uint moved, uint val, int cycles )
	{
		if ( (a & WriteBack) != 0 ) cpu.R[Reg( a, RnShift )] = moved;
		cpu.R[Reg( a, RdShift )] = val;
		return Finish( s, a, Index( a ) + 1, (a & Arm7) != 0 ? cycles : DataCycles9( a, cycles ) );
	}

	[MethodImpl( MethodImplOptions.AggressiveInlining )]
	private static long FinishStore( long s, ARM cpu, ulong a, uint moved, int cycles )
	{
		if ( (a & WriteBack) != 0 ) cpu.R[Reg( a, RnShift )] = moved;
		return Finish( s, a, Index( a ) + 1, (a & Arm7) != 0 ? cycles : DataCycles9( a, cycles ) );
	}

	private static bool Faults( ARM cpu, uint addr, int access )
		=> cpu is ARMv5 arm9 ? (arm9.PU_Map[addr >> 12] & access) == 0 : addr < 0x4000;

	private static long LoadSlow( long s, ARM cpu, ulong a, uint addr, uint moved, int size )
	{
		if ( Faults( cpu, addr, 1 ) )
			return cpu.NDS.JIT.Continue( cpu, s );

		cpu.Budget = s;
		uint val = 0;
		if ( size == 4 ) cpu.DataRead32( addr, ref val );
		else if ( size == 2 ) cpu.DataRead16( addr, ref val );
		else cpu.DataRead8( addr, ref val );

		if ( (a & Rotate) != 0 ) val = ARM.ROR( val, (addr & 3) << 3 );
		if ( (a & SignExtend) != 0 ) val = size == 2 ? (uint)(short)val : (uint)(sbyte)val;
		if ( (a & WriteBack) != 0 ) cpu.R[Reg( a, RnShift )] = moved;
		cpu.R[Reg( a, RdShift )] = val;

		if ( (a & Arm7) == 0 )
			return FinishSlow( cpu, Index( a ), DataCycles9( a, cpu.DataCycles ) );

		cpu.AddCycles_CDI();
		return FinishSlow( cpu, Index( a ), cpu.Cycles );
	}

	private static long StoreSlow( long s, ARM cpu, ulong a, uint addr, uint moved, int size )
	{
		if ( Faults( cpu, addr, 2 ) )
			return cpu.NDS.JIT.Continue( cpu, s );

		cpu.Budget = s;
		uint val = cpu.R[Reg( a, RdShift )];
		if ( size == 4 ) cpu.DataWrite32( addr, val );
		else if ( size == 2 ) cpu.DataWrite16( addr, (ushort)val );
		else cpu.DataWrite8( addr, (byte)val );

		if ( (a & WriteBack) != 0 ) cpu.R[Reg( a, RnShift )] = moved;

		if ( (a & Arm7) == 0 )
			return FinishSlow( cpu, Index( a ), DataCycles9( a, cpu.DataCycles ) );

		cpu.AddCycles_CD();
		return FinishSlow( cpu, Index( a ), cpu.Cycles );
	}

	[ActionGraphNode( "nds.jit.ldr" ), Pure, MethodImpl( MethodImplOptions.AggressiveInlining )]
	public static long Ldr( long s, ARM cpu, ulong a, ulong b )
	{
		if ( !At( s, a ) ) return s;
		uint origin = (a & Absolute) != 0 ? 0 : cpu.R[Reg( a, RnShift )];
		uint moved = origin + Offset( cpu, a, b );
		uint addr = (a & PreIndex) != 0 ? moved : origin;
		int cycles = (a & Arm7) != 0 ? ((ARMv4)cpu).FastRead32( addr, out uint val ) : ((ARMv5)cpu).FastRead32( addr, out val );
		if ( cycles < 0 ) return LoadSlow( s, cpu, a, addr, moved, 4 );
		if ( (a & Rotate) != 0 ) val = ARM.ROR( val, (addr & 3) << 3 );
		return FinishLoad( s, cpu, a, moved, val, cycles );
	}

	[ActionGraphNode( "nds.jit.ldrh" ), Pure, MethodImpl( MethodImplOptions.AggressiveInlining )]
	public static long Ldrh( long s, ARM cpu, ulong a, ulong b )
	{
		if ( !At( s, a ) ) return s;
		uint origin = cpu.R[Reg( a, RnShift )];
		uint moved = origin + Offset( cpu, a, b );
		uint addr = (a & PreIndex) != 0 ? moved : origin;
		int cycles = (a & Arm7) != 0 ? ((ARMv4)cpu).FastRead16( addr, out uint val ) : ((ARMv5)cpu).FastRead16( addr, out val );
		if ( cycles < 0 ) return LoadSlow( s, cpu, a, addr, moved, 2 );
		return FinishLoad( s, cpu, a, moved, (a & SignExtend) != 0 ? (uint)(short)val : val, cycles );
	}

	[ActionGraphNode( "nds.jit.ldrb" ), Pure, MethodImpl( MethodImplOptions.AggressiveInlining )]
	public static long Ldrb( long s, ARM cpu, ulong a, ulong b )
	{
		if ( !At( s, a ) ) return s;
		uint origin = cpu.R[Reg( a, RnShift )];
		uint moved = origin + Offset( cpu, a, b );
		uint addr = (a & PreIndex) != 0 ? moved : origin;
		int cycles = (a & Arm7) != 0 ? ((ARMv4)cpu).FastRead8( addr, out uint val ) : ((ARMv5)cpu).FastRead8( addr, out val );
		if ( cycles < 0 ) return LoadSlow( s, cpu, a, addr, moved, 1 );
		return FinishLoad( s, cpu, a, moved, (a & SignExtend) != 0 ? (uint)(sbyte)val : val, cycles );
	}

	[ActionGraphNode( "nds.jit.str" ), Pure, MethodImpl( MethodImplOptions.AggressiveInlining )]
	public static long Str( long s, ARM cpu, ulong a, ulong b )
	{
		if ( !At( s, a ) ) return s;
		uint origin = cpu.R[Reg( a, RnShift )];
		uint moved = origin + Offset( cpu, a, b );
		uint addr = (a & PreIndex) != 0 ? moved : origin;
		uint val = cpu.R[Reg( a, RdShift )];
		int cycles = (a & Arm7) != 0 ? ((ARMv4)cpu).FastWrite32( addr, val ) : ((ARMv5)cpu).FastWrite32( addr, val );
		if ( cycles < 0 ) return StoreSlow( s, cpu, a, addr, moved, 4 );
		return FinishStore( s, cpu, a, moved, cycles );
	}

	[ActionGraphNode( "nds.jit.strh" ), Pure, MethodImpl( MethodImplOptions.AggressiveInlining )]
	public static long Strh( long s, ARM cpu, ulong a, ulong b )
	{
		if ( !At( s, a ) ) return s;
		uint origin = cpu.R[Reg( a, RnShift )];
		uint moved = origin + Offset( cpu, a, b );
		uint addr = (a & PreIndex) != 0 ? moved : origin;
		ushort val = (ushort)cpu.R[Reg( a, RdShift )];
		int cycles = (a & Arm7) != 0 ? ((ARMv4)cpu).FastWrite16( addr, val ) : ((ARMv5)cpu).FastWrite16( addr, val );
		if ( cycles < 0 ) return StoreSlow( s, cpu, a, addr, moved, 2 );
		return FinishStore( s, cpu, a, moved, cycles );
	}

	[ActionGraphNode( "nds.jit.strb" ), Pure, MethodImpl( MethodImplOptions.AggressiveInlining )]
	public static long Strb( long s, ARM cpu, ulong a, ulong b )
	{
		if ( !At( s, a ) ) return s;
		uint origin = cpu.R[Reg( a, RnShift )];
		uint moved = origin + Offset( cpu, a, b );
		uint addr = (a & PreIndex) != 0 ? moved : origin;
		byte val = (byte)cpu.R[Reg( a, RdShift )];
		int cycles = (a & Arm7) != 0 ? ((ARMv4)cpu).FastWrite8( addr, val ) : ((ARMv5)cpu).FastWrite8( addr, val );
		if ( cycles < 0 ) return StoreSlow( s, cpu, a, addr, moved, 1 );
		return FinishStore( s, cpu, a, moved, cycles );
	}

	[ActionGraphNode( "nds.jit.bx" ), Pure, MethodImpl( MethodImplOptions.AggressiveInlining )]
	public static long Bx( long s, ARM cpu, ulong a, ulong b )
	{
		if ( !At( s, a ) ) return s;
		return Exchange( s, cpu, a, b );
	}

	private static long Exchange( long s, ARM cpu, ulong a, ulong b )
	{
		uint target = cpu.R[Reg( a, RmShift )];
		if ( !cpu.NDS.JIT.Jump( cpu, target, out int cycles, out _ ) ) return cpu.NDS.JIT.Interpret( cpu, s );
		if ( (a & Link) != 0 ) cpu.R[14] = (uint)b;
		return Finish( s, a, Indirect, cycles );
	}

	[ActionGraphNode( "nds.jit.ldm" ), Pure, MethodImpl( MethodImplOptions.AggressiveInlining )]
	public static long Ldm( long s, ARM cpu, ulong a, ulong b )
	{
		if ( !At( s, a ) ) return s;
		return LoadMultiple( s, cpu, a, b );
	}

	private static long LoadMultiple( long s, ARM cpu, ulong a, ulong b )
	{
		uint list = (uint)(a >> ListShift) & 0xFFFF;
		int count = BitOperations.PopCount( list );
		int rn = Reg( a, RnShift );
		uint origin = cpu.R[rn];
		bool jumps = (list & 0x8000) != 0;

		uint addr = origin;
		uint moved = origin + (uint)count * 4;
		if ( (a & Subtract) != 0 ) addr = moved = origin - (uint)count * 4;
		if ( (a & PreIndex) != 0 == ((a & Subtract) == 0) ) addr += 4;
		addr &= ~3u;

		if ( !cpu.FastRange( addr, count, false, out byte[] mem, out uint offset ) )
			return jumps ? cpu.NDS.JIT.Interpret( cpu, s ) : CallHandler( s, cpu, a, b );

		int numD = cpu.DataCycles;
		int cycles = 0;
		int numC = Cycles( a );
		if ( jumps )
		{
			uint target = NDS.Read32( mem, offset + (uint)(count - 1) * 4 );
			if ( cpu.Num == 1 ) target = (a & Accumulate) != 0 ? target | 1 : target & ~1u;
			if ( !cpu.NDS.JIT.Jump( cpu, target, out cycles, out numC ) ) return cpu.NDS.JIT.Interpret( cpu, s );
		}

		for ( uint rest = list & 0x7FFF; rest != 0; rest &= rest - 1, offset += 4 )
			cpu.R[BitOperations.TrailingZeroCount( rest )] = NDS.Read32( mem, offset );

		if ( (a & WriteBack) != 0 ) cpu.R[rn] = moved;

		if ( (a & Arm7) != 0 )
		{
			cpu.AddCycles_CDI();
			cycles += cpu.Cycles;
			cpu.Cycles = 0;
		}
		else
		{
			cycles += Math.Max( numC + numD - 6, Math.Max( numC, numD ) );
		}

		return Finish( s, a, jumps ? Indirect : Index( a ) + 1, cycles );
	}

	[ActionGraphNode( "nds.jit.stm" ), Pure, MethodImpl( MethodImplOptions.AggressiveInlining )]
	public static long Stm( long s, ARM cpu, ulong a, ulong b )
	{
		if ( !At( s, a ) ) return s;
		return StoreMultiple( s, cpu, a, b );
	}

	private static long StoreMultiple( long s, ARM cpu, ulong a, ulong b )
	{
		uint list = (uint)(a >> ListShift) & 0xFFFF;
		int count = BitOperations.PopCount( list );
		int rn = Reg( a, RnShift );
		uint origin = cpu.R[rn];

		uint addr = origin;
		uint moved = origin + (uint)count * 4;
		if ( (a & Subtract) != 0 ) addr = moved = origin - (uint)count * 4;
		if ( (a & PreIndex) != 0 == ((a & Subtract) == 0) ) addr += 4;
		addr &= ~3u;

		if ( !cpu.FastRange( addr, count, true, out byte[] mem, out uint offset ) )
			return CallHandler( s, cpu, a, b );

		for ( uint rest = list; rest != 0; rest &= rest - 1, offset += 4 )
			NDS.Write32( mem, offset, cpu.R[BitOperations.TrailingZeroCount( rest )] );

		if ( (a & WriteBack) != 0 ) cpu.R[rn] = moved;

		int cycles;
		if ( (a & Arm7) != 0 )
		{
			cpu.AddCycles_CD();
			cycles = cpu.Cycles;
			cpu.Cycles = 0;
		}
		else
		{
			cycles = DataCycles9( a, cpu.DataCycles );
		}

		return Finish( s, a, Index( a ) + 1, cycles );
	}

	[ActionGraphNode( "nds.jit.mrs" ), Pure, MethodImpl( MethodImplOptions.AggressiveInlining )]
	public static long Mrs( long s, ARM cpu, ulong a, ulong b )
	{
		if ( !At( s, a ) ) return s;
		cpu.R[Reg( a, RdShift )] = cpu.CPSR;
		return Finish( s, a );
	}

	[ActionGraphNode( "nds.jit.msr" ), Pure, MethodImpl( MethodImplOptions.AggressiveInlining )]
	public static long Msr( long s, ARM cpu, ulong a, ulong b )
	{
		if ( !At( s, a ) ) return s;
		return WriteStatus( s, cpu, a, (uint)b, (a & OperandMask) == Immediate ? (uint)(b >> 32) : cpu.R[Reg( a, RmShift )] );
	}

	private static long WriteStatus( long s, ARM cpu, ulong a, uint mask, uint val )
	{
		uint psr = (cpu.CPSR & ~mask) | ((val | 0x10) & mask);
		if ( ((psr ^ cpu.CPSR) & 0x1F) != 0 || (psr & 0x1F) == 0x10 )
			return cpu.NDS.JIT.Interpret( cpu, s );

		cpu.CPSR = psr;
		if ( cpu.StopExecution == 0 )
			return Finish( s, a );

		cpu.Budget = s;
		return FinishSlow( cpu, Index( a ), Cycles( a ) );
	}

	[ActionGraphNode( "nds.jit.call" ), Pure, MethodImpl( MethodImplOptions.AggressiveInlining )]
	public static long Call( long s, ARM cpu, ulong a, ulong b )
	{
		if ( !At( s, a ) ) return s;
		return CallHandler( s, cpu, a, b );
	}

	private static long CallHandler( long s, ARM cpu, ulong a, ulong b )
	{
		cpu.Budget = s >> BudgetShift << BudgetShift;
		uint pc = (uint)(b >> 32);
		cpu.R[15] = pc;
		cpu.CurInstr = (uint)b;
		if ( (a & Arm7) == 0 ) cpu.CodeCycles = Cycles( a );

		ARMInterpreter.Lookup( cpu, cpu.CurInstr )( cpu );

		if ( cpu.R[15] != pc )
			return Live;

		return FinishSlow( cpu, Index( a ), cpu.Cycles );
	}

	[ActionGraphNode( "nds.jit.interpret" ), Pure, MethodImpl( MethodImplOptions.AggressiveInlining )]
	public static long Interpret( long s, ARM cpu, ulong a, ulong b )
	{
		if ( !At( s, a ) ) return s;
		return cpu.NDS.JIT.Interpret( cpu, s );
	}
}
