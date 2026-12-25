namespace Emulotl.Switch;

public sealed partial class ShaderTranslator
{
	private const int HalfFormat = 1;
	private const int DoubleFormat = 3;

	private bool EmitConversion()
	{
		switch ( _instruction.Operation )
		{
			case ShaderOperation.F2f:
				EmitFloatToFloat();
				return true;
			case ShaderOperation.F2i:
				EmitFloatToInteger();
				return true;
			case ShaderOperation.I2f:
				EmitIntegerToFloat();
				return true;
			case ShaderOperation.I2i:
				EmitIntegerToInteger();
				return true;
			default:
				return false;
		}
	}

	private string ConvertedFloat()
	{
		ShaderInstruction op = _instruction;
		string value = SecondOperand( isFloat: true );
		int format = op.Field( 10, 2 );
		if ( format == DoubleFormat )
			Miss( "Double conversion" );

		value = format == HalfFormat ? $"f16tof32({value}{(op.Has( 41 ) ? " >> 16" : "")})" : AsFloat( value );
		return Modify( value, op.Has( 49 ), op.Has( 45 ) );
	}

	private void WriteConverted( string value )
	{
		int format = _instruction.Field( 8, 2 );
		if ( format == DoubleFormat )
			Miss( "Double conversion" );

		if ( format == HalfFormat )
			Write( _instruction.Rd, $"f32tof16({value})" );
		else
			WriteFloat( value );
	}

	private static string Round( int mode, string value ) => mode switch
	{
		0 => $"RoundEven({value})",
		1 => $"floor({value})",
		2 => $"ceil({value})",
		_ => $"trunc({value})",
	};

	private void EmitFloatToFloat()
	{
		const int Rounds = 4;

		ShaderInstruction op = _instruction;
		string value = ConvertedFloat();
		int mode = op.Field( 40, 3 ) & 4 | op.Field( 39, 2 );
		if ( op.Field( 8, 2 ) == op.Field( 10, 2 ) && (mode & Rounds) != 0 )
			value = Round( mode & 3, value );
		WriteConverted( Clamp( value, op.Has( 50 ) ) );
	}

	private void EmitFloatToInteger()
	{
		const int Signed = 4;
		const int Word = 1;
		const int Quad = 3;

		ShaderInstruction op = _instruction;
		int format = op.Field( 10, 3 ) & Signed | op.Field( 8, 2 );
		if ( (format & 3) == Quad )
			Miss( "F2i 64" );

		string value = Round( op.Field( 39, 2 ), ConvertedFloat() );
		bool isSigned = (format & Signed) != 0;
		value = isSigned ? $"ToSigned({value})" : $"ToUnsigned({value})";
		if ( (format & 3) == Word )
			value = isSigned ? $"clamp({value}, -32768, 32767)" : $"min({value}, 65535u)";
		Write( op.Rd, $"uint({value})" );
	}

	private static string ExtractPart( string value, int format, int part, bool isSigned ) => format switch
	{
		0 => isSigned ? $"uint(int({value} << {24 - part * 8}) >> 24)" : $"(({value} >> {part * 8}) & 0xFFu)",
		1 => isSigned ? $"uint(int({value} << {Math.Max( 16 - part * 8, 0 )}) >> 16)" : $"(({value} >> {part * 8}) & 0xFFFFu)",
		_ => value,
	};

	private static string ModifyInteger( string value, bool isAbsolute, bool isNegated )
	{
		if ( isAbsolute )
			value = $"uint(abs(int({value})))";
		return Negate( value, isNegated );
	}

	private void EmitIntegerToFloat()
	{
		const int Signed = 4;

		ShaderInstruction op = _instruction;
		int format = op.Field( 11, 3 ) & Signed | op.Field( 10, 2 );
		bool isSigned = (format & Signed) != 0;
		string value = ModifyInteger( SecondOperand( isFloat: false ), op.Has( 49 ), op.Has( 45 ) );
		value = ExtractPart( value, format & 3, op.Field( 41, 2 ), isSigned );
		WriteConverted( isSigned ? $"float(int({value}))" : $"float({value})" );
	}

	private void EmitIntegerToInteger()
	{
		const int Signed = 4;

		ShaderInstruction op = _instruction;
		int source = op.Field( 11, 3 ) & Signed | op.Field( 10, 2 );
		int target = op.Field( 10, 3 ) & Signed | op.Field( 8, 2 );
		string value = ExtractPart( SecondOperand( isFloat: false ), source & 3, op.Field( 41, 2 ), (source & Signed) != 0 );
		value = ModifyInteger( value, op.Has( 49 ), op.Has( 45 ) );
		if ( op.Has( 50 ) )
		{
			value = target switch
			{
				0 => $"min({value}, 0xFFu)",
				1 => $"min({value}, 0xFFFFu)",
				4 => $"uint(clamp(int({value}), -128, 127))",
				5 => $"uint(clamp(int({value}), -32768, 32767))",
				_ => value,
			};
		}

		WriteInteger( value, op.Has( FlagBit ) );
	}
}
