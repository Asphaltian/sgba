namespace Emulotl.Switch;

public sealed partial class ShaderTranslator
{
	private const int FlagBit = 47;

	private static string Number( uint value ) => $"0x{value:X}u";

	private static string AsFloat( string value )
	{
		if ( value == "0u" )
			return "0.0";
		return IsFloatLocal( value ) ? RemoveCast( value ) : $"asfloat({value})";
	}

	private static string AsSigned( string value ) => $"int({value})";

	private static string Modify( string value, bool isAbsolute, bool isNegated )
	{
		if ( isAbsolute )
			value = $"abs({value})";
		return isNegated ? $"(-{value})" : value;
	}

	private static string Negate( string value, bool isNegated ) => isNegated ? $"(0u - {value})" : value;

	private static string Invert( string value, bool isInverted ) => isInverted ? $"(~{value})" : value;

	private static string Clamp( string value, bool isClamped ) => isClamped ? $"saturate({value})" : value;

	private static string Select( string condition, string first, string second ) => $"({condition} ? {first} : {second})";

	private static string AsMask( string condition ) => $"({condition} ? 0xFFFFFFFFu : 0u)";

	private string Uniform( int slot, int offset )
	{
		_shader.UniformSizes[slot] = Math.Max( _shader.UniformSizes[slot], offset + 1 );
		return $"Heap[u{slot} + {offset}]";
	}

	private string Uniform() => Uniform( _instruction.Field( 34, 5 ), _instruction.Field( 20, 14 ) );

	private string SecondOperand( bool isFloat ) => _instruction.Form switch
	{
		OperandForm.Register => Register( _instruction.Rb ),
		OperandForm.Immediate => Number( (uint)(isFloat ? _instruction.Immediate20 << 12 : _instruction.Immediate20) ),
		OperandForm.UniformThird => Register( _instruction.Rc ),
		_ => Uniform(),
	};

	private string ThirdOperand() => _instruction.Form == OperandForm.UniformThird ? Uniform() : Register( _instruction.Rc );

	private string FloatA() => AsFloat( Register( _instruction.Ra ) );

	private string FloatB() => AsFloat( SecondOperand( isFloat: true ) );

	private string FloatC() => AsFloat( ThirdOperand() );

	private void WriteFloat( string value, bool setsFlags = false )
	{
		if ( setsFlags )
		{
			value = Temporary( "float", value );
			Line( $"isZero = {value} == 0.0;" );
			Line( $"isNegative = {value} < 0.0;" );
		}

		Assign( _instruction.Rd, value, isFloat: true );
	}

	private void WriteInteger( string value, bool setsFlags = false, bool isExtended = false )
	{
		if ( setsFlags )
		{
			value = Temporary( "uint", value );
			SetFlags( value, isExtended );
		}

		Write( _instruction.Rd, value );
	}

	private void SetFlags( string value, bool isExtended )
	{
		Line( isExtended ? $"isZero = isZero && {value} == 0u;" : $"isZero = {value} == 0u;" );
		Line( $"isNegative = int({value}) < 0;" );
	}

	private static string Predicate( int index, bool isInverted )
	{
		if ( index == ShaderInstruction.TruePredicate )
			return isInverted ? "false" : "true";
		return isInverted ? $"!p{index}" : $"p{index}";
	}

	private string SourcePredicate() => Predicate( _instruction.Field( 39, 3 ), _instruction.Has( 42 ) );

	private void WritePredicate( int index, string value )
	{
		if ( index == ShaderInstruction.TruePredicate )
			return;

		_hasPredicateChange = true;
		Line( $"p{index} = {value};" );
	}

	private static string Combine( int operation, string first, string second ) => operation switch
	{
		0 => second == "true" ? first : $"({first} && {second})",
		1 => $"({first} || {second})",
		2 => $"({first} != {second})",
		_ => first,
	};

	private void WritePredicates( string value )
	{
		int operation = _instruction.Field( 45, 2 );
		string second = SourcePredicate();
		string name = Temporary( "bool", value );
		string positive = Combine( operation, name, second );
		string negative = Combine( operation, $"!{name}", second );
		if ( second is not "true" and not "false" )
		{
			positive = Temporary( "bool", positive );
			negative = Temporary( "bool", negative );
		}

		WritePredicate( _instruction.Field( 3, 3 ), positive );
		WritePredicate( _instruction.Field( 0, 3 ), negative );
	}

	private void WriteComparison( string value, bool isFloat, bool setsFlags, bool isExtended = false )
	{
		value = Combine( _instruction.Field( 45, 2 ), value, SourcePredicate() );
		if ( isFloat )
			WriteFloat( Select( value, "1.0", "0.0" ), setsFlags );
		else
			WriteInteger( AsMask( value ), setsFlags, isExtended );
	}

	private static string CompareFloats( int condition, string first, string second )
	{
		const int Unordered = 8;
		string isUnordered = $"(isnan({first}) || isnan({second}))";
		switch ( condition )
		{
			case 0:
				return "false";
			case 7:
				return $"!{isUnordered}";
			case Unordered:
				return isUnordered;
			case 15:
				return "true";
		}

		string comparison = $"({first} {GetComparison( condition & 7 )} {second})";
		return (condition & Unordered) != 0 ? $"({comparison} || {isUnordered})" : comparison;
	}

	private static string GetComparison( int condition ) => condition switch
	{
		1 => "<",
		2 => "==",
		3 => "<=",
		4 => ">",
		5 => "!=",
		_ => ">=",
	};

	private static string Condition( ShaderCondition condition ) => condition switch
	{
		ShaderCondition.Never => "false",
		ShaderCondition.Less => "((isNegative && !isZero) != hasOverflow)",
		ShaderCondition.Equal => "(!isNegative && isZero)",
		ShaderCondition.LessEqual => "(isNegative != (isZero || hasOverflow))",
		ShaderCondition.Greater => "(isNegative == hasOverflow && !isZero)",
		ShaderCondition.NotEqual => "!isZero",
		ShaderCondition.GreaterEqual => "(isNegative == hasOverflow)",
		ShaderCondition.Ordered => "!(isNegative && isZero)",
		ShaderCondition.Unordered => "(isNegative && isZero)",
		ShaderCondition.LessUnordered => "(isNegative != hasOverflow)",
		ShaderCondition.EqualUnordered => "isZero",
		ShaderCondition.LessEqualUnordered => "(isNegative != hasOverflow || isZero)",
		ShaderCondition.GreaterUnordered => "(!isNegative != (hasOverflow || isZero))",
		ShaderCondition.NotEqualUnordered => "(isNegative || !isZero)",
		ShaderCondition.GreaterEqualUnordered => "((!isNegative || isZero) != hasOverflow)",
		ShaderCondition.NoOverflow => "!hasOverflow",
		ShaderCondition.NoCarry => "!hasCarry",
		ShaderCondition.Positive => "!isNegative",
		ShaderCondition.LowerSame => "(isZero || !hasCarry)",
		ShaderCondition.Higher => "(hasCarry && !isZero)",
		ShaderCondition.Negative => "isNegative",
		ShaderCondition.Carry => "hasCarry",
		ShaderCondition.Overflow => "hasOverflow",
		ShaderCondition.CsmTa or ShaderCondition.CsmTr => "false",
		ShaderCondition.FcsmTa or ShaderCondition.FcsmTr => "false",
		ShaderCondition.SignedLessEqual => "(isNegative || isZero)",
		ShaderCondition.SignedGreater => "!(isNegative || isZero)",
		_ => "true",
	};
}
