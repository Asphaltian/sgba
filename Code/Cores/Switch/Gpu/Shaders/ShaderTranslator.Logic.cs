namespace Emulotl.Switch;

public sealed partial class ShaderTranslator
{
	private const int PredicateCount = 7;

	private static readonly string[] _flags = { "isZero", "isNegative", "hasCarry", "hasOverflow" };

	private bool EmitLogic()
	{
		ShaderInstruction op = _instruction;
		bool setsFlags = op.Has( FlagBit );
		switch ( op.Operation )
		{
			case ShaderOperation.Mov:
				Write( op.Rd, SecondOperand( isFloat: false ) );
				return true;
			case ShaderOperation.Mov32:
				Write( op.Rd, Number( op.Wide ) );
				return true;
			case ShaderOperation.Sel:
				Write( op.Rd, Select( SourcePredicate(), Register( op.Ra ), SecondOperand( isFloat: false ) ) );
				return true;
			case ShaderOperation.Lop:
				EmitLogical( op.Field( 41, 2 ), SecondOperand( isFloat: false ), op.Has( 39 ), op.Has( 40 ), op.Field( 44, 2 ), op.Field( 48, 3 ), setsFlags, op.Has( 43 ) );
				return true;
			case ShaderOperation.Lop32:
				EmitLogical( op.Field( 53, 2 ), Number( op.Wide ), op.Has( 55 ), op.Has( 56 ), 0, ShaderInstruction.TruePredicate, op.Has( 52 ), op.Has( 57 ) );
				return true;
			case ShaderOperation.Lop3:
				EmitTruthTable();
				return true;
			case ShaderOperation.Shl:
				WriteInteger( ShiftLeft( Register( op.Ra ), SecondOperand( isFloat: false ), op.Has( 39 ) ), setsFlags );
				return true;
			case ShaderOperation.Shr:
			{
				string value = op.Has( 40 ) ? $"reversebits({Register( op.Ra )})" : Register( op.Ra );
				WriteInteger( ShiftRight( value, SecondOperand( isFloat: false ), op.Has( 39 ), op.Has( 48 ) ), setsFlags );
				return true;
			}
			case ShaderOperation.ShfLeft:
			case ShaderOperation.ShfRight:
				EmitFunnelShift();
				return true;
			case ShaderOperation.Bfe:
			{
				string value = op.Has( 40 ) ? $"reversebits({Register( op.Ra )})" : Register( op.Ra );
				string range = SecondOperand( isFloat: false );
				string function = op.Has( 48 ) ? "ExtractSigned" : "Extract";
				WriteInteger( $"{function}({value}, {range} & 0xFFu, ({range} >> 8) & 0xFFu)", setsFlags );
				return true;
			}
			case ShaderOperation.Bfi:
			{
				string range = SecondOperand( isFloat: false );
				WriteInteger( $"Insert({ThirdOperand()}, {Register( op.Ra )}, {range} & 0xFFu, ({range} >> 8) & 0xFFu)", setsFlags );
				return true;
			}
			case ShaderOperation.Flo:
			{
				string value = Invert( SecondOperand( isFloat: false ), op.Has( 40 ) );
				if ( op.Has( 41 ) )
					value = $"firstbitlow(reversebits({value}))";
				else
					value = op.Has( 48 ) ? $"firstbithigh({AsSigned( value )})" : $"firstbithigh({value})";
				WriteInteger( $"uint({value})", setsFlags );
				return true;
			}
			case ShaderOperation.Popc:
				WriteInteger( $"countbits({Invert( SecondOperand( isFloat: false ), op.Has( 40 ) )})", setsFlags );
				return true;
			case ShaderOperation.Pset:
			{
				string value = Combine( op.Field( 45, 2 ), CombinePredicates(), SourcePredicate() );
				Write( op.Rd, op.Has( 44 ) ? Select( value, "0x3F800000u", "0u" ) : AsMask( value ) );
				return true;
			}
			case ShaderOperation.Psetp:
				WritePredicates( CombinePredicates() );
				return true;
			case ShaderOperation.Cset:
			{
				string value = Combine( op.Field( 45, 2 ), Condition( (ShaderCondition)op.Field( 8, 5 ) ), SourcePredicate() );
				Write( op.Rd, op.Has( 44 ) ? Select( value, "0x3F800000u", "0u" ) : AsMask( value ) );
				return true;
			}
			case ShaderOperation.Csetp:
				WritePredicates( Condition( (ShaderCondition)op.Field( 8, 5 ) ) );
				return true;
			case ShaderOperation.P2r:
				EmitPredicatesToRegister();
				return true;
			case ShaderOperation.R2p:
				EmitRegisterToPredicates();
				return true;
			default:
				return false;
		}
	}

	private string CombinePredicates()
	{
		string first = Predicate( _instruction.Field( 12, 3 ), _instruction.Has( 15 ) );
		string second = Predicate( _instruction.Field( 29, 3 ), _instruction.Has( 32 ) );
		return Combine( _instruction.Field( 24, 2 ), first, second );
	}

	private void EmitLogical( int operation, string second, bool isFirstInverted, bool isSecondInverted, int test, int predicate, bool setsFlags, bool isExtended )
	{
		string first = Invert( Register( _instruction.Ra ), isFirstInverted );
		second = Invert( second, isSecondInverted );
		string value = operation switch
		{
			0 => $"({first} & {second})",
			1 => $"({first} | {second})",
			2 => $"({first} ^ {second})",
			_ => second,
		};
		WriteLogical( value, test, predicate, setsFlags, isExtended );
	}

	private void WriteLogical( string value, int test, int predicate, bool setsFlags, bool isExtended )
	{
		if ( predicate != ShaderInstruction.TruePredicate )
		{
			value = Temporary( "uint", value );
			WritePredicate( predicate, test switch
			{
				0 => "false",
				1 => "true",
				2 => $"{value} == 0u",
				_ => $"{value} != 0u",
			} );
		}

		WriteInteger( value, setsFlags, isExtended );
	}

	private void EmitTruthTable()
	{
		ShaderInstruction op = _instruction;
		bool isRegister = op.Form == OperandForm.Register;
		int table = op.Field( isRegister ? 28 : 48, 8 );
		string first = Register( op.Ra );
		string second = SecondOperand( isFloat: false );
		string third = Register( op.Rc );

		int whenSet = table >> 4;
		int whenClear = table & 0xF;
		string value;
		if ( whenSet == whenClear )
			value = CombineBits( whenSet, second, third );
		else if ( whenClear == 0 )
			value = whenSet == 0xF ? first : $"({first} & {CombineBits( whenSet, second, third )})";
		else if ( whenSet == 0 )
			value = whenClear == 0xF ? $"(~{first})" : $"(~{first} & {CombineBits( whenClear, second, third )})";
		else if ( whenSet == 0xF )
			value = $"({first} | {CombineBits( whenClear, second, third )})";
		else if ( whenSet == (whenClear ^ 0xF) )
			value = $"({first} ^ {CombineBits( whenClear, second, third )})";
		else
			value = $"(({first} & {CombineBits( whenSet, second, third )}) | (~{first} & {CombineBits( whenClear, second, third )}))";

		int bit = isRegister ? 38 : op.Form == OperandForm.Uniform ? 56 : 57;
		WriteLogical( value, isRegister ? op.Field( 36, 2 ) : 0, isRegister ? op.Field( 48, 3 ) : ShaderInstruction.TruePredicate, op.Has( FlagBit ), op.Has( bit ) );
	}

	private static string CombineBits( int table, string first, string second ) => table switch
	{
		0x0 => "0u",
		0x1 => $"(~({first} | {second}))",
		0x2 => $"(~{first} & {second})",
		0x3 => $"(~{first})",
		0x4 => $"({first} & ~{second})",
		0x5 => $"(~{second})",
		0x6 => $"({first} ^ {second})",
		0x7 => $"(~({first} & {second}))",
		0x8 => $"({first} & {second})",
		0x9 => $"(~({first} ^ {second}))",
		0xA => second,
		0xB => $"(~{first} | {second})",
		0xC => first,
		0xD => $"({first} | ~{second})",
		0xE => $"({first} | {second})",
		_ => "0xFFFFFFFFu",
	};

	private string ShiftLeft( string value, string amount, bool isWrapped )
	{
		if ( _instruction.Form == OperandForm.Immediate )
		{
			int shift = isWrapped ? _instruction.Immediate20 & 0x1F : _instruction.Immediate20;
			return (uint)shift < 32 ? $"({value} << {shift})" : "0u";
		}

		return isWrapped ? $"({value} << ({amount} & 31u))" : Select( $"{amount} < 32u", $"({value} << ({amount} & 31u))", "0u" );
	}

	private string ShiftRight( string value, string amount, bool isWrapped, bool isSigned )
	{
		string source = isSigned ? AsSigned( value ) : value;
		string overflow = isSigned ? $"uint({source} >> 31)" : "0u";
		if ( _instruction.Form == OperandForm.Immediate )
		{
			int shift = isWrapped ? _instruction.Immediate20 & 0x1F : _instruction.Immediate20;
			return (uint)shift < 32 ? $"uint({source} >> {shift})" : overflow;
		}

		string shifted = $"uint({source} >> ({amount} & 31u))";
		return isWrapped ? shifted : Select( $"{amount} < 32u", shifted, overflow );
	}

	private void EmitFunnelShift()
	{
		ShaderInstruction op = _instruction;
		string amount = op.Form == OperandForm.Immediate ? Number( (uint)op.Field( 20, 6 ) ) : Register( op.Rb );
		int kind = op.Field( 37, 2 );
		string function = op.Operation == ShaderOperation.ShfLeft ? "FunnelLeft" : "FunnelRight";
		string isLong = kind >= 2 ? "true" : "false";
		string isSigned = kind == 3 ? "true" : "false";
		string isWrapped = op.Has( 50 ) ? "true" : "false";
		WriteInteger( $"{function}({Register( op.Ra )}, {Register( op.Rc )}, {amount}, {isLong}, {isSigned}, {isWrapped})", op.Has( FlagBit ) );
	}

	private void EmitPredicatesToRegister()
	{
		ShaderInstruction op = _instruction;
		int shift = op.Field( 41, 2 ) * 8;
		int count = op.Has( 40 ) ? _flags.Length : PredicateCount;
		string mask = Temporary( "uint", $"({SecondOperand( isFloat: false )} & 0xFFu) << {shift}" );
		string bits = Temporary( "uint", "0u" );
		for ( int i = 0; i < count; i++ )
			Line( $"{bits} |= {(op.Has( 40 ) ? _flags[i] : Predicate( i, false ))} ? {Number( 1u << i + shift )} : 0u;" );
		Write( op.Rd, $"({Register( op.Ra )} & ~{mask}) | ({bits} & {mask})" );
	}

	private void EmitRegisterToPredicates()
	{
		ShaderInstruction op = _instruction;
		int shift = op.Field( 41, 2 ) * 8;
		int count = op.Has( 40 ) ? _flags.Length : PredicateCount;
		string value = Temporary( "uint", $"{Register( op.Ra )} >> {shift}" );
		string mask = Temporary( "uint", SecondOperand( isFloat: false ) );
		for ( int i = 0; i < count; i++ )
		{
			string name = op.Has( 40 ) ? _flags[i] : Predicate( i, false );
			Line( $"if ( ({mask} & {Number( 1u << i )}) != 0u ) {name} = ({value} & {Number( 1u << i )}) != 0u;" );
		}

		_hasPredicateChange = true;
	}
}
