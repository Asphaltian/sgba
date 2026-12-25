using System.Numerics;

namespace Emulotl.Switch;

public sealed partial class ArmDecoder
{
	private static readonly Type D = typeof( RegD );
	private static readonly Type N = typeof( RegN );
	private static readonly Type M = typeof( RegM );
	private static readonly Type A = typeof( RegA );
	private static readonly Type K = typeof( Imm );
	private static readonly Type J = typeof( Imm2 );

	private static readonly Type[] Conditions =
	[
		typeof( Equal ), typeof( CarrySet ), typeof( Negative ), typeof( Overflow ), typeof( UnsignedHigher ), typeof( SignedAtLeast ), typeof( SignedGreater ), typeof( Always ),
	];

	private static readonly Type[] Shifts = [typeof( Lsl ), typeof( Lsr ), typeof( Asr ), typeof( Ror )];
	private static readonly Type[] Extends = [typeof( Uxtb ), typeof( Uxth ), typeof( Uxtw ), typeof( Uxtx ), typeof( Sxtb ), typeof( Sxth ), typeof( Sxtw ), typeof( Uxtx )];
	private static readonly Type[] Logics = [typeof( AndLogic ), typeof( OrrLogic ), typeof( EorLogic ), typeof( AndLogic )];
	private static readonly Type[] Accesses = [typeof( Access8 ), typeof( Access16 ), typeof( Access32 ), typeof( Access64 )];

	private readonly Dictionary<uint, Inst> _seen = new();

	private uint _code;
	private ulong _pc;
	private Inst _inst;
	private bool _relative;

	private uint Bits( int low, int count ) => _code >> low & (1u << count) - 1;
	private bool Bit( int index ) => (_code >> index & 1) != 0;
	private long Signed( int low, int count ) => (long)((ulong)_code << (64 - low - count)) >> (64 - count);

	private static byte Zero( uint register ) => (byte)(register == 31 ? ArmThread.ZR : register);
	private static Type Size( bool is64 ) => is64 ? typeof( X ) : typeof( W );
	private static Type Flag( bool on ) => on ? typeof( Yes ) : typeof( No );
	private static Type Condition( uint code ) => (code & 1) != 0 && code < 14 ? Of( typeof( Unless<> ), Conditions[code >> 1] ) : Conditions[code >> 1];
	private static Type Value( Type index ) => Of( typeof( RegValue<> ), index );

	private static Type Of( Type definition, params Type[] arguments ) => TypeTree.Make( definition, arguments );

	private void Emit( Type definition, params Type[] arguments ) => _inst.Op = Operation.Get( Of( definition, arguments ) );

	private void EmitUndefined()
	{
		_relative = true;
		_inst = new Inst { Imm = _code, Imm2 = _pc, Flow = Flow.Exit };
		Emit( typeof( Undefined<,> ), K, J );
	}

	private void EmitNothing() => _inst.Op = Operation.Get( typeof( Nothing ) );

	public Inst Decode( uint code, ulong pc )
	{
		if ( _seen.TryGetValue( code, out Inst known ) )
			return known;

		_code = code;
		_pc = pc;
		_relative = false;
		_inst = new Inst { D = Zero( Bits( 0, 5 ) ), N = Zero( Bits( 5, 5 ) ), M = Zero( Bits( 16, 5 ) ), A = Zero( Bits( 10, 5 ) ) };

		switch ( Bits( 25, 4 ) )
		{
			case 8:
			case 9:
				DecodeImmediate();
				break;
			case 10:
			case 11:
				DecodeBranch();
				break;
			case 4:
			case 6:
			case 12:
			case 14:
				DecodeMemory();
				break;
			case 5:
			case 13:
				DecodeRegister();
				break;
			case 7:
			case 15:
				_inst.D = (byte)Bits( 0, 5 );
				_inst.N = (byte)Bits( 5, 5 );
				_inst.M = (byte)Bits( 16, 5 );
				_inst.A = (byte)Bits( 10, 5 );
				DecodeVector();
				break;
		}

		if ( _inst.Op == null )
			EmitUndefined();
		if ( !_relative )
			_seen[code] = _inst;
		return _inst;
	}

	private void DecodeImmediate()
	{
		bool is64 = Bit( 31 );
		uint operation = Bits( 29, 2 );
		switch ( Bits( 23, 3 ) )
		{
			case 0:
			case 1:
				_relative = true;
				long distance = Signed( 5, 19 ) << 2 | (long)Bits( 29, 2 );
				_inst.Imm = is64 ? (_pc & ~0xFFFUL) + (ulong)(distance << 12) : _pc + (ulong)distance;
				Emit( typeof( SetValue<,,> ), typeof( X ), D, Of( typeof( ImmValue<> ), K ) );
				break;

			case 2:
				_inst.Imm = Bits( 10, 12 ) << (Bit( 22 ) ? 12 : 0);
				_inst.N = (byte)Bits( 5, 5 );
				if ( !Bit( 29 ) ) _inst.D = (byte)Bits( 0, 5 );
				EmitAddSub( is64, Of( typeof( ImmValue<> ), K ) );
				break;

			case 4:
				if ( !DecodeMask( Bit( 22 ), Bits( 10, 6 ), Bits( 16, 6 ), is64, out ulong mask, out _ ) || mask == (is64 ? ulong.MaxValue : uint.MaxValue) )
					break;
				_inst.Imm = mask;
				if ( operation != 3 ) _inst.D = (byte)Bits( 0, 5 );
				EmitLogic( operation, is64, Of( typeof( ImmValue<> ), K ) );
				break;

			case 5:
				int shift = (int)Bits( 21, 2 ) * 16;
				if ( !is64 && shift >= 32 ) break;
				_inst.Imm = Bits( 5, 16 );
				if ( operation == 3 )
				{
					_inst.Imm2 = (ulong)shift;
					Emit( typeof( MoveKeep<,,,> ), Size( is64 ), D, K, J );
				}
				else if ( operation != 1 )
				{
					_inst.Imm <<= shift;
					if ( operation == 0 ) _inst.Imm = ~_inst.Imm;
					if ( !is64 ) _inst.Imm = (uint)_inst.Imm;
					Emit( typeof( SetValue<,,> ), Size( is64 ), D, Of( typeof( ImmValue<> ), K ) );
				}
				break;

			case 6:
				if ( Bit( 22 ) != is64 || !is64 && (Bit( 21 ) || Bit( 15 )) ) break;
				_inst.Imm = Bits( 16, 6 );
				_inst.Imm2 = Bits( 10, 6 );
				if ( operation == 1 )
				{
					if ( !DecodeMask( is64, Bits( 10, 6 ), Bits( 16, 6 ), is64, out ulong rotated, out ulong top ) ) break;
					_inst.Imm2 = rotated & top;
					Emit( typeof( BitfieldInsert<,,,,> ), Size( is64 ), D, N, K, J );
				}
				else if ( operation != 3 )
				{
					Emit( typeof( BitfieldExtract<,,,,,> ), Size( is64 ), Flag( operation == 0 ), D, N, K, J );
				}
				break;

			case 7:
				if ( operation != 0 || Bit( 22 ) != is64 || Bit( 21 ) || !is64 && Bit( 15 ) ) break;
				_inst.Imm = Bits( 10, 6 );
				Emit( typeof( Extract<,,,,> ), Size( is64 ), D, N, M, K );
				break;
		}
	}

	private static bool DecodeMask( bool n, uint last, uint rotate, bool is64, out ulong mask, out ulong top )
	{
		mask = top = 0;
		uint pattern = (n ? 64u : 0) | ~last & 63;
		if ( pattern < 2 || !is64 && n ) return false;

		int size = 1 << BitOperations.Log2( pattern );
		int s = (int)last & (size - 1);
		int r = (int)rotate & (size - 1);
		ulong element = Ones( s + 1 );
		ulong rotated = r == 0 ? element : (element >> r | element << (size - r)) & Ones( size );
		ulong topElement = Ones( ((s - r) & (size - 1)) + 1 );
		for ( int at = 0; at < 64; at += size )
		{
			mask |= rotated << at;
			top |= topElement << at;
		}

		if ( !is64 )
		{
			mask = (uint)mask;
			top = (uint)top;
		}

		return true;
	}

	private static ulong Ones( int count ) => count == 64 ? ulong.MaxValue : (1UL << count) - 1;

	private void EmitAddSub( bool is64, Type operand )
	{
		bool flags = Bit( 29 );
		_inst.WritesFlags = flags;
		Emit( Bit( 30 ) ? typeof( Sub<,,,,> ) : typeof( Add<,,,,> ), Size( is64 ), flags ? typeof( SetFlags ) : typeof( KeepFlags ), D, N, operand );
	}

	private void EmitLogic( uint operation, bool is64, Type operand )
	{
		bool flags = operation == 3;
		if ( operation == 1 && _inst.N == ArmThread.ZR )
		{
			Emit( typeof( SetValue<,,> ), Size( is64 ), D, operand );
			return;
		}

		_inst.WritesFlags = flags;
		Emit( typeof( Logic<,,,,,> ), Logics[operation], Size( is64 ), flags ? typeof( SetFlags ) : typeof( KeepFlags ), D, N, operand );
	}

	private void DecodeRegister()
	{
		bool is64 = Bit( 31 );
		uint operation = Bits( 29, 2 );
		if ( !Bit( 28 ) )
		{
			_inst.Imm = Bits( 10, 6 );
			if ( !Bit( 24 ) || !Bit( 21 ) )
			{
				if ( !is64 && Bit( 15 ) || Bit( 24 ) && Bits( 22, 2 ) == 3 ) return;
				Type operand = _inst.Imm == 0 ? Value( M ) : Of( typeof( ShiftedValue<,,,> ), Size( is64 ), Shifts[Bits( 22, 2 )], M, K );
				if ( Bit( 24 ) )
					EmitAddSub( is64, operand );
				else
					EmitLogic( operation, is64, Bit( 21 ) ? Of( typeof( NotValue<> ), operand ) : operand );
				return;
			}

			_inst.Imm = Bits( 10, 3 );
			if ( Bits( 22, 2 ) != 0 || _inst.Imm > 4 ) return;
			_inst.N = (byte)Bits( 5, 5 );
			if ( !Bit( 29 ) ) _inst.D = (byte)Bits( 0, 5 );
			EmitAddSub( is64, Of( typeof( ExtendedValue<,,> ), Extends[Bits( 13, 3 )], M, K ) );
			return;
		}

		if ( Bit( 24 ) )
		{
			DecodeMultiply( is64 );
			return;
		}

		switch ( Bits( 21, 3 ) )
		{
			case 0:
				if ( Bits( 10, 6 ) != 0 ) return;
				_inst.ReadsFlags = true;
				_inst.WritesFlags = Bit( 29 );
				Emit( typeof( AddCarry<,,,,> ), Size( is64 ), Bit( 29 ) ? typeof( SetFlags ) : typeof( KeepFlags ), D, N, Bit( 30 ) ? Of( typeof( NotValue<> ), Value( M ) ) : Value( M ) );
				break;

			case 2:
				if ( !Bit( 29 ) || Bit( 10 ) || Bit( 4 ) ) return;
				_inst.ReadsFlags = _inst.WritesFlags = true;
				_inst.Imm = Bits( 0, 4 );
				_inst.Imm2 = Bits( 16, 5 );
				Emit( typeof( CompareIf<,,,,,> ), Size( is64 ), Flag( Bit( 30 ) ), Condition( Bits( 12, 4 ) ), N, Bit( 11 ) ? Of( typeof( ImmValue<> ), J ) : Value( M ), K );
				break;

			case 4:
				if ( Bit( 29 ) || Bit( 11 ) ) return;
				_inst.ReadsFlags = true;
				Emit( typeof( Select<,,,,,,> ), Size( is64 ), Condition( Bits( 12, 4 ) ), D, N, M, Flag( Bit( 30 ) ), Flag( Bit( 10 ) ) );
				break;

			case 6:
				if ( Bit( 29 ) ) return;
				if ( Bit( 30 ) ) DecodeUnary( is64 );
				else DecodeBinary( is64 );
				break;
		}
	}

	private void DecodeUnary( bool is64 )
	{
		if ( Bits( 16, 5 ) != 0 ) return;
		Type operation = Bits( 10, 6 ) switch
		{
			0 => typeof( ReverseBits ),
			1 => typeof( ReverseBytes16 ),
			2 => typeof( ReverseBytes32 ),
			3 when is64 => typeof( ReverseBytes64 ),
			4 => typeof( CountZeros ),
			5 => typeof( CountSigns ),
			_ => null,
		};
		if ( operation != null )
			Emit( typeof( BitUnary<,,,> ), operation, Size( is64 ), D, N );
	}

	private void DecodeBinary( bool is64 )
	{
		uint operation = Bits( 10, 6 );
		switch ( operation )
		{
			case 2:
			case 3:
				Emit( typeof( Divide<,,,,> ), Size( is64 ), Flag( operation == 3 ), D, N, M );
				break;
			case 8:
			case 9:
			case 10:
			case 11:
				Emit( typeof( ShiftVariable<,,,,> ), Shifts[operation & 3], Size( is64 ), D, N, M );
				break;
			case >= 16 and < 24:
				if ( is64 != ((operation & 3) == 3) ) return;
				_inst.Imm = 1UL << (int)(operation & 3);
				_inst.Imm2 = (operation & 4) != 0 ? 0x82F63B78 : 0xEDB88320;
				Emit( typeof( Crc<,,,,> ), D, N, M, K, J );
				break;
		}
	}

	private void DecodeMultiply( bool is64 )
	{
		if ( Bits( 29, 2 ) != 0 ) return;
		uint operation = Bits( 21, 3 );
		if ( operation == 0 )
		{
			Emit( typeof( MultiplyAdd<,,,,,> ), Size( is64 ), Flag( Bit( 15 ) ), D, N, M, A );
			return;
		}

		if ( !is64 ) return;
		if ( operation is 1 or 5 )
			Emit( typeof( MultiplyLong<,,,,,> ), operation == 1 ? typeof( Sxtw ) : typeof( Uxtw ), Flag( Bit( 15 ) ), D, N, M, A );
		else if ( (operation is 2 or 6) && !Bit( 15 ) )
			Emit( typeof( MultiplyHigh<,,,> ), Flag( operation == 2 ), D, N, M );
	}

	private void DecodeBranch()
	{
		uint top = Bits( 29, 3 );
		if ( top is 0 or 4 )
		{
			_relative = true;
			_inst.Imm = _pc + (ulong)(Signed( 0, 26 ) << 2);
			_inst.Imm2 = _pc + 4;
			_inst.Flow = top == 0 ? Flow.Jump : Flow.Call;
			if ( top == 0 ) Emit( typeof( JumpTo<> ), K );
			else Emit( typeof( CallTo<,> ), K, J );
			return;
		}

		if ( top is 1 or 5 )
		{
			_relative = true;
			_inst.Flow = Flow.Conditional;
			_inst.Imm = _pc + (ulong)((Bit( 25 ) ? Signed( 5, 14 ) : Signed( 5, 19 )) << 2);
			_inst.Imm2 = Bits( 19, 5 ) | Bits( 31, 1 ) << 5;
			Type condition = Bit( 25 ) ? Of( typeof( BitClear<,> ), D, J ) : Of( typeof( RegisterZero<,> ), Size( Bit( 31 ) ), D );
			Emit( typeof( JumpIf<,> ), Bit( 24 ) ? Of( typeof( Unless<> ), condition ) : condition, K );
			return;
		}

		if ( top == 2 )
		{
			if ( Bits( 24, 2 ) != 0 || Bit( 4 ) ) return;
			_relative = true;
			_inst.Imm = _pc + (ulong)(Signed( 5, 19 ) << 2);
			_inst.ReadsFlags = true;
			_inst.Flow = Flow.Conditional;
			Emit( typeof( JumpIf<,> ), Condition( Bits( 0, 4 ) ), K );
			return;
		}

		if ( top != 6 ) return;

		if ( Bit( 25 ) )
		{
			if ( Bits( 10, 11 ) != 0x7C0 || Bits( 0, 5 ) != 0 ) return;
			_relative = true;
			uint kind = Bits( 21, 4 );
			_inst.Flow = kind == 1 ? Flow.Call : Flow.Indirect;
			_inst.Imm = _pc + 4;
			if ( kind is 0 or 2 ) Emit( typeof( JumpRegister<> ), N );
			else if ( kind == 1 ) Emit( typeof( CallRegister<,> ), N, K );
			return;
		}

		if ( !Bit( 24 ) )
		{
			if ( Bits( 21, 3 ) != 0 || Bits( 0, 5 ) != 1 ) return;
			_relative = true;
			_inst.Flow = Flow.Exit;
			_inst.Imm = Bits( 5, 16 );
			_inst.Imm2 = _pc + 4;
			Emit( typeof( SupervisorCall<,> ), K, J );
			return;
		}

		DecodeSystem();
	}

	private void DecodeSystem()
	{
		const uint AllAccesses = 3;

		uint register = Bits( 5, 16 );
		if ( Bits( 20, 2 ) == 1 || Bits( 20, 2 ) == 3 )
		{
			Type system = register switch
			{
				0xDE82 => typeof( TpidrRegister ),
				0xDE83 => typeof( TpidrroRegister ),
				0xDA10 => typeof( NzcvRegister ),
				0xDA20 => typeof( FpcrRegister ),
				0xDA21 => typeof( FpsrRegister ),
				0xDF00 => Of( typeof( FixedRegister<> ), Constant( 19200000 ) ),
				0xDF01 or 0xDF02 => typeof( CounterRegister ),
				0xD801 => Of( typeof( FixedRegister<> ), Constant( 0x8444C004 ) ),
				0xD807 => Of( typeof( FixedRegister<> ), Constant( 4 ) ),
				_ => null,
			};
			if ( system == null ) return;
			_inst.ReadsFlags = register == 0xDA10 && Bit( 21 );
			Emit( Bit( 21 ) ? typeof( ReadSystem<,> ) : typeof( WriteSystem<,> ), system, D );
			return;
		}

		if ( register == 0x5BA1 )
			Emit( typeof( ZeroCacheLine<> ), D );
		else if ( (_code & 0xFFFFF0FF) == 0xD503305F )
			_inst.Op = Operation.Get( typeof( ClearExclusive ) );
		else if ( (_code & 0xFFFFF0DF) == 0xD503309F && Bits( 8, 2 ) == AllAccesses )
			_inst.Op = Operation.Get( typeof( MemoryBarrier ) );
		else if ( register == 0x5BA9 )
		{
			_inst.Flow = Flow.Exit;
			_inst.Imm = _pc + 4;
			_relative = true;
			Emit( typeof( InvalidateCode<,> ), D, K );
		}
		else
			EmitNothing();
	}

	public static Type Constant( ulong value )
	{
		int count = value <= byte.MaxValue ? 1 : value <= ushort.MaxValue ? 2 : value <= uint.MaxValue ? 4 : 8;
		Type[] parts = new Type[count];
		for ( int i = 0; i < count; i++ )
			parts[i] = Sizes.Get( (int)(value >> 8 * (count - 1 - i) & 0xFF) + 1 );
		return Of( count switch
		{
			1 => typeof( Const1<> ),
			2 => typeof( Const2<,> ),
			4 => typeof( Const4<,,,> ),
			_ => typeof( Const8<,,,,,,,> ),
		}, parts );
	}
}
