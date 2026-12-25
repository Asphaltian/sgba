namespace Emulotl.Switch;

public sealed partial class ShaderTranslator
{
	private const int PackedHalves = 0;
	private const int BothFull = 1;

	private bool EmitHalf()
	{
		ShaderInstruction op = _instruction;
		bool isRegister = op.Form == OperandForm.Register;
		string wide = Halves( Number( op.Wide ), PackedHalves );
		switch ( op.Operation )
		{
			case ShaderOperation.Hadd2:
			{
				string a = Modify( Halves( Register( op.Ra ), op.Field( 47, 2 ) ), op.Has( 44 ), op.Has( 43 ) );
				bool isImmediate = op.Form == OperandForm.Immediate;
				string b = Modify( SecondHalves(), !isImmediate && op.Has( isRegister ? 30 : 54 ), !isImmediate && op.Has( isRegister ? 31 : 56 ) );
				WriteHalves( Clamp( Add( a, b ), op.Has( isRegister ? 32 : 52 ) ), op.Field( 49, 2 ) );
				return true;
			}
			case ShaderOperation.Hadd2Wide:
				WriteHalves( Clamp( Add( Modify( Halves( Register( op.Ra ), op.Field( 53, 2 ) ), false, op.Has( 56 ) ), wide ), op.Has( 52 ) ), PackedHalves );
				return true;
			case ShaderOperation.Hmul2:
			{
				bool isImmediate = op.Form == OperandForm.Immediate;
				string a = Modify( Halves( Register( op.Ra ), op.Field( 47, 2 ) ), op.Has( 44 ), !isRegister && op.Has( 43 ) );
				string b = Modify( SecondHalves(), !isImmediate && op.Has( isRegister ? 30 : 54 ), isRegister && op.Has( 31 ) );
				WriteHalves( Clamp( Multiply( a, b ), op.Has( isRegister ? 32 : 52 ) ), op.Field( 49, 2 ) );
				return true;
			}
			case ShaderOperation.Hmul2Wide:
				WriteHalves( Clamp( Multiply( Halves( Register( op.Ra ), op.Field( 53, 2 ) ), wide ), op.Has( 52 ) ), PackedHalves );
				return true;
			case ShaderOperation.Hfma2:
				EmitHalfMultiplyAdd( isRegister );
				return true;
			case ShaderOperation.Hfma2Wide:
				WriteHalves( MultiplyAdd( Halves( Register( op.Ra ), op.Field( 47, 2 ) ), wide, Modify( Halves( Register( op.Rd ), PackedHalves ), false, op.Has( 51 ) ) ), PackedHalves );
				return true;
			case ShaderOperation.Hset2:
			case ShaderOperation.Hsetp2:
				EmitHalfComparison( isRegister );
				return true;
			default:
				return false;
		}
	}

	private static string Halves( string value, int swizzle ) => swizzle switch
	{
		PackedHalves => $"UnpackHalves({value})",
		BothFull => $"{AsFloat( value )}.xx",
		2 => $"f16tof32({value}).xx",
		_ => $"f16tof32({value} >> 16).xx",
	};

	private string SecondHalves()
	{
		ShaderInstruction op = _instruction;
		switch ( op.Form )
		{
			case OperandForm.Register:
				return Halves( Register( op.Rb ), op.Field( 28, 2 ) );
			case OperandForm.UniformThird:
				return Halves( Register( op.Rc ), op.Field( 53, 2 ) );
			case OperandForm.Immediate:
				uint low = (uint)op.Field( 20, 10 ) << 6;
				uint high = (uint)(op.Field( 47, 10 ) & 0x200 | op.Field( 30, 9 )) << 6;
				return Halves( Number( low | high << 16 ), PackedHalves );
			default:
				return Halves( Uniform(), BothFull );
		}
	}

	private void WriteHalves( string value, int format )
	{
		string name = Temporary( "float2", value );
		string target = Register( _instruction.Rd );
		Write( _instruction.Rd, format switch
		{
			PackedHalves => $"PackHalves({name})",
			BothFull => $"asuint({name}.x)",
			2 => $"f32tof16({name}.x) | ({target} & 0xFFFF0000u)",
			_ => $"({target} & 0xFFFFu) | (f32tof16({name}.y) << 16)",
		} );
	}

	private void EmitHalfMultiplyAdd( bool isRegister )
	{
		ShaderInstruction op = _instruction;
		string a = Halves( Register( op.Ra ), op.Field( 47, 2 ) );
		string b = Modify( SecondHalves(), false, op.Form != OperandForm.Immediate && op.Has( isRegister ? 31 : 56 ) );
		string c = op.Form == OperandForm.UniformThird ? Halves( Uniform(), BothFull ) : Halves( Register( op.Rc ), op.Field( isRegister ? 35 : 53, 2 ) );
		c = Modify( c, false, op.Has( isRegister ? 30 : 51 ) );
		WriteHalves( Clamp( MultiplyAdd( a, b, c ), op.Has( isRegister ? 32 : 52 ) ), op.Field( 49, 2 ) );
	}

	private void EmitHalfComparison( bool isRegister )
	{
		ShaderInstruction op = _instruction;
		bool isImmediate = op.Form == OperandForm.Immediate;
		string a = Temporary( "float2", Modify( Halves( Register( op.Ra ), op.Field( 47, 2 ) ), op.Has( 44 ), op.Has( 43 ) ) );
		string b = Temporary( "float2", Modify( SecondHalves(), !isImmediate && op.Has( isRegister ? 30 : 54 ), !isImmediate && op.Has( isRegister ? 31 : 56 ) ) );
		int condition = op.Field( isRegister ? 35 : 49, 4 );
		string low = Temporary( "bool", CompareFloats( condition, $"{a}.x", $"{b}.x" ) );
		string high = Temporary( "bool", CompareFloats( condition, $"{a}.y", $"{b}.y" ) );
		int operation = op.Field( 45, 2 );
		string source = SourcePredicate();

		if ( op.Operation == ShaderOperation.Hset2 )
		{
			string first = Combine( operation, low, source );
			string second = Combine( operation, high, source );
			bool isFloat = op.Has( isRegister ? 49 : 53 );
			Write( op.Rd, $"{Select( first, isFloat ? "0x3C00u" : "0xFFFFu", "0u" )} | {Select( second, isFloat ? "0x3C000000u" : "0xFFFF0000u", "0u" )}" );
			return;
		}

		if ( op.Has( isRegister ? 49 : 53 ) )
		{
			WritePredicates( $"{low} && {high}" );
			return;
		}

		string positive = Temporary( "bool", Combine( operation, low, source ) );
		string negative = Temporary( "bool", Combine( operation, high, source ) );
		WritePredicate( op.Field( 3, 3 ), positive );
		WritePredicate( op.Field( 0, 3 ), negative );
	}
}
