namespace Emulotl.Switch;

public sealed partial class ShaderTranslator
{
	private bool EmitInteger()
	{
		ShaderInstruction op = _instruction;
		bool setsFlags = op.Has( FlagBit );
		switch ( op.Operation )
		{
			case ShaderOperation.Iadd:
				EmitAdd( SecondOperand( isFloat: false ), op.Field( 48, 2 ), op.Has( 43 ), setsFlags );
				return true;
			case ShaderOperation.Iadd32:
				EmitAdd( Number( op.Wide ), op.Field( 55, 2 ), op.Has( 53 ), op.Has( 52 ) );
				return true;
			case ShaderOperation.Iadd3:
				EmitTripleAdd();
				return true;
			case ShaderOperation.Imad:
				EmitMultiply( SecondOperand( isFloat: false ), ThirdOperand(), op.Field( 51, 2 ), op.Has( 48 ), op.Has( 53 ), op.Has( 54 ) );
				return true;
			case ShaderOperation.Imad32:
				EmitMultiply( Number( op.Wide ), Register( op.Rd ), op.Field( 55, 2 ), op.Has( 54 ), op.Has( 57 ), op.Has( 53 ) );
				return true;
			case ShaderOperation.Imul:
				EmitMultiply( SecondOperand( isFloat: false ), null, 0, op.Has( 40 ), op.Has( 41 ), op.Has( 39 ) );
				return true;
			case ShaderOperation.Imul32:
				EmitMultiply( Number( op.Wide ), null, 0, op.Has( 54 ), op.Has( 55 ), op.Has( 53 ) );
				return true;
			case ShaderOperation.Iscadd:
				EmitShiftAdd( SecondOperand( isFloat: false ), op.Field( 39, 5 ), op.Field( 48, 2 ), setsFlags );
				return true;
			case ShaderOperation.Iscadd32:
				EmitShiftAdd( Number( op.Wide ), op.Field( 53, 5 ), 0, op.Has( 52 ) );
				return true;
			case ShaderOperation.Lea:
				WriteInteger( $"{Negate( $"({Register( op.Ra )} << {op.Field( 39, 5 )})", op.Has( 45 ) )} + {SecondOperand( isFloat: false )}" );
				return true;
			case ShaderOperation.LeaHi:
				EmitHighAddress();
				return true;
			case ShaderOperation.Xmad:
				EmitWordMultiply();
				return true;
			case ShaderOperation.Imnmx:
			{
				string type = op.Has( 48 ) ? "int" : "uint";
				string value = SelectExtreme( SourcePredicate(), $"{type}({Register( op.Ra )})", $"{type}({SecondOperand( isFloat: false )})" );
				WriteInteger( $"uint({value})", setsFlags );
				return true;
			}
			case ShaderOperation.Icmp:
				WriteInteger( Select( CompareIntegers( op.Field( 49, 3 ), ThirdOperand(), "0u", op.Has( 48 ), false ), Register( op.Ra ), SecondOperand( isFloat: false ) ) );
				return true;
			case ShaderOperation.Iset:
				WriteComparison( CompareIntegers( op.Field( 49, 3 ), Register( op.Ra ), SecondOperand( isFloat: false ), op.Has( 48 ), op.Has( 43 ) ), op.Has( 44 ), setsFlags, op.Has( 43 ) );
				return true;
			case ShaderOperation.Isetp:
				WritePredicates( CompareIntegers( op.Field( 49, 3 ), Register( op.Ra ), SecondOperand( isFloat: false ), op.Has( 48 ), op.Has( 43 ) ) );
				return true;
			default:
				return false;
		}
	}

	private void EmitAdd( string second, int negation, bool isExtended, bool setsFlags )
	{
		string first = Negate( Register( _instruction.Ra ), negation == 2 );
		second = Negate( second, negation == 1 );
		if ( negation == 3 )
			second = $"({second} + 1u)";
		AddWithFlags( first, second, isExtended ? "(hasCarry ? 1u : 0u)" : null, setsFlags );
	}

	private void AddWithFlags( string first, string second, string carry, bool setsFlags )
	{
		string sum = carry is null ? $"{first} + {second}" : $"{first} + {second} + {carry}";
		if ( !setsFlags )
		{
			WriteInteger( sum );
			return;
		}

		first = Temporary( "uint", first );
		second = Temporary( "uint", second );
		sum = Temporary( "uint", carry is null ? $"{first} + {second}" : $"{first} + {second} + {carry}" );
		SetAddFlags( sum, first, second, carry is not null );
		Write( _instruction.Rd, sum );
	}

	private void SetAddFlags( string sum, string first, string second, bool isExtended )
	{
		Line( isExtended ? $"hasCarry = {sum} < {first} || (hasCarry && {sum} == {first});" : $"hasCarry = {sum} < {first};" );
		Line( $"hasOverflow = int(({sum} ^ {first}) & ~({first} ^ {second})) < 0;" );
		SetFlags( sum, isExtended );
	}

	private void EmitTripleAdd()
	{
		ShaderInstruction op = _instruction;
		bool hasParts = op.Form == OperandForm.Register;
		string a = Negate( GetHalf( Register( op.Ra ), hasParts ? op.Field( 35, 2 ) : 0 ), op.Has( 51 ) );
		string b = Negate( GetHalf( SecondOperand( isFloat: false ), hasParts ? op.Field( 33, 2 ) : 0 ), op.Has( 50 ) );
		string c = Negate( GetHalf( Register( op.Rc ), hasParts ? op.Field( 31, 2 ) : 0 ), op.Has( 49 ) );
		string sum = (hasParts ? op.Field( 37, 2 ) : 0) switch
		{
			1 => $"(({a} + {b}) >> 16)",
			2 => $"(({a} + {b}) << 16)",
			_ => $"({a} + {b})",
		};
		WriteInteger( $"{sum} + {c}" );
	}

	private static string GetHalf( string value, int part ) => part switch
	{
		1 => $"({value} & 0xFFFFu)",
		2 => $"({value} >> 16)",
		_ => value,
	};

	private void EmitMultiply( string second, string third, int negation, bool isFirstSigned, bool isSecondSigned, bool isHigh )
	{
		string first = Register( _instruction.Ra );
		second = Negate( second, negation == 2 );
		string product = isHigh
			? $"MultiplyHigh({first}, {second}, {(isFirstSigned ? "true" : "false")}, {(isSecondSigned ? "true" : "false")})"
			: $"({first} * {second})";
		WriteInteger( third is null ? product : $"{product} + {Negate( third, negation == 1 )}" );
	}

	private void EmitShiftAdd( string second, int shift, int negation, bool setsFlags )
	{
		string first = Negate( $"({Register( _instruction.Ra )} << {shift})", negation == 2 );
		AddWithFlags( first, Negate( second, negation == 1 ), null, setsFlags );
	}

	private void EmitHighAddress()
	{
		ShaderInstruction op = _instruction;
		bool isRegister = op.Form == OperandForm.Register;
		int shift = op.Field( isRegister ? 28 : 51, 5 );
		string low = Register( op.Ra );
		string high = Register( op.Rc );
		string address = shift == 0 ? high : $"(({high} << {shift}) | ({low} >> {32 - shift}))";
		if ( op.Has( isRegister ? 37 : 56 ) )
			address = $"(~{address} + (({low} << {shift}) == 0u ? 1u : 0u))";
		WriteInteger( $"{address} + {SecondOperand( isFloat: false )}" );
	}

	private void EmitWordMultiply()
	{
		const int AddLow = 1;
		const int AddHigh = 2;
		const int AdjustSigns = 3;
		const int AddShifted = 4;

		ShaderInstruction op = _instruction;
		bool isUniform = op.Form == OperandForm.Uniform;
		bool isThird = op.Form == OperandForm.UniformThird;
		bool hasUniform = isUniform || isThird;

		string second = op.Form == OperandForm.Immediate ? Number( (uint)op.Field( 20, 16 ) ) : SecondOperand( isFloat: false );
		string third = ThirdOperand();
		int mode = op.Field( 50, hasUniform ? 2 : 3 );
		bool isExtended = op.Has( hasUniform ? 54 : 38 );
		bool isMerged = isThird ? false : op.Has( isUniform ? 56 : 37 );
		bool isShifted = isThird ? false : op.Has( isUniform ? 55 : 36 );
		bool isSecondHigh = op.Form != OperandForm.Immediate && op.Has( hasUniform ? 52 : 35 );

		string a = Temporary( "uint", GetWord( Register( op.Ra ), op.Has( 53 ), op.Has( 48 ) ) );
		string b = Temporary( "uint", GetWord( second, isSecondHigh, op.Has( 49 ) ) );
		string product = isShifted ? $"(({a} * {b}) << 16)" : $"({a} * {b})";
		third = mode switch
		{
			AddLow => $"({third} & 0xFFFFu)",
			AddHigh => $"({third} >> 16)",
			AddShifted => $"({third} + ({second} << 16))",
			AdjustSigns => $"({third} - (({a} >> 31) << 16) - (({b} >> 31) << 16))",
			_ => third,
		};

		string sum = isExtended ? $"{product} + (hasCarry ? 1u : 0u)" : $"{product} + {third}";
		if ( op.Has( FlagBit ) )
		{
			product = Temporary( "uint", product );
			third = Temporary( "uint", third );
			sum = Temporary( "uint", isExtended ? $"{product} + (hasCarry ? 1u : 0u)" : $"{product} + {third}" );
			SetAddFlags( sum, product, third, isExtended );
		}

		WriteInteger( isMerged ? $"(({sum}) & 0xFFFFu) | ({second} << 16)" : sum );
	}

	private static string GetWord( string value, bool isHigh, bool isSigned )
	{
		if ( isSigned )
			return isHigh ? $"uint(int({value}) >> 16)" : $"uint(int({value} << 16) >> 16)";
		return isHigh ? $"({value} >> 16)" : $"({value} & 0xFFFFu)";
	}

	private static string CompareIntegers( int condition, string first, string second, bool isSigned, bool isExtended )
	{
		switch ( condition )
		{
			case 0:
				return "false";
			case 7:
				return "true";
		}

		string type = isSigned ? "int" : "uint";
		string left = $"{type}({first})";
		string right = $"{type}({second})";
		if ( !isExtended )
			return $"({left} {GetComparison( condition )} {right})";

		string isEqual = $"({first} == {second})";
		return condition switch
		{
			1 => $"({left} < {right} || ({isEqual} && !hasCarry))",
			2 => $"({isEqual} && isZero)",
			3 => $"({left} < {right} || ({isEqual} && (isZero || !hasCarry)))",
			4 => $"({left} > {right} || ({isEqual} && !isZero && hasCarry))",
			5 => $"(!{isEqual} || !isZero)",
			_ => $"({left} > {right} || ({isEqual} && hasCarry))",
		};
	}
}
