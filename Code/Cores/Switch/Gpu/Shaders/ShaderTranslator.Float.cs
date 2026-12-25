namespace Emulotl.Switch;

public sealed partial class ShaderTranslator
{
	private bool EmitFloat()
	{
		ShaderInstruction op = _instruction;
		bool setsFlags = op.Has( FlagBit );
		switch ( op.Operation )
		{
			case ShaderOperation.Fadd:
			{
				string a = Modify( FloatA(), op.Has( 46 ), op.Has( 48 ) );
				string b = Modify( FloatB(), op.Has( 49 ), op.Has( 45 ) );
				WriteFloat( Clamp( Add( a, b ), op.Has( 50 ) ), setsFlags );
				return true;
			}
			case ShaderOperation.Fadd32:
			{
				string a = Modify( FloatA(), op.Has( 54 ), op.Has( 56 ) );
				string b = Modify( AsFloat( Number( op.Wide ) ), op.Has( 57 ), op.Has( 53 ) );
				WriteFloat( Add( a, b ), op.Has( 52 ) );
				return true;
			}
			case ShaderOperation.Fmul:
			{
				string a = FloatA();
				string scale = op.Field( 41, 3 ) switch
				{
					1 => "0.5",
					2 => "0.25",
					3 => "0.125",
					4 => "8.0",
					5 => "4.0",
					6 => "2.0",
					_ => null,
				};
				if ( scale is not null )
					a = Multiply( a, scale );
				WriteFloat( Clamp( Multiply( a, Modify( FloatB(), false, op.Has( 48 ) ) ), op.Has( 50 ) ), setsFlags );
				return true;
			}
			case ShaderOperation.Fmul32:
				WriteFloat( Clamp( Multiply( FloatA(), AsFloat( Number( op.Wide ) ) ), op.Has( 55 ) ), op.Has( 52 ) );
				return true;
			case ShaderOperation.Ffma:
			{
				string b = Modify( FloatB(), false, op.Has( 48 ) );
				string c = Modify( FloatC(), false, op.Has( 49 ) );
				WriteFloat( Clamp( MultiplyAdd( FloatA(), b, c ), op.Has( 50 ) ), setsFlags );
				return true;
			}
			case ShaderOperation.Ffma32:
			{
				string b = Modify( AsFloat( Number( op.Wide ) ), false, op.Has( 56 ) );
				string c = Modify( AsFloat( Register( op.Rd ) ), false, op.Has( 57 ) );
				WriteFloat( Clamp( MultiplyAdd( FloatA(), b, c ), op.Has( 55 ) ), op.Has( 52 ) );
				return true;
			}
			case ShaderOperation.Fmnmx:
			{
				string a = Modify( FloatA(), op.Has( 46 ), op.Has( 48 ) );
				string b = Modify( FloatB(), op.Has( 49 ), op.Has( 45 ) );
				WriteFloat( SelectExtreme( SourcePredicate(), a, b ), setsFlags );
				return true;
			}
			case ShaderOperation.Fcmp:
				WriteInteger( Select( CompareFloats( op.Field( 48, 4 ), FloatC(), "0.0" ), Register( op.Ra ), SecondOperand( isFloat: true ) ) );
				return true;
			case ShaderOperation.Fset:
			{
				string a = Modify( FloatA(), op.Has( 54 ), op.Has( 43 ) );
				string b = Modify( FloatB(), op.Has( 44 ), op.Has( 53 ) );
				WriteComparison( CompareFloats( op.Field( 48, 4 ), a, b ), op.Has( 52 ), setsFlags );
				return true;
			}
			case ShaderOperation.Fsetp:
			{
				string a = Modify( FloatA(), op.Has( 7 ), op.Has( 43 ) );
				string b = Modify( FloatB(), op.Has( 44 ), op.Has( 6 ) );
				WritePredicates( CompareFloats( op.Field( 48, 4 ), a, b ) );
				return true;
			}
			case ShaderOperation.Rro:
				WriteFloat( Modify( FloatB(), op.Has( 49 ), op.Has( 45 ) ) );
				return true;
			case ShaderOperation.Mufu:
				EmitFunction();
				return true;
			default:
				return false;
		}
	}

	private static string Add( string first, string second ) => $"ExactAdd({first}, {second})";

	private static string Multiply( string first, string second ) => $"ExactMultiply({first}, {second})";

	private static string MultiplyAdd( string first, string second, string third ) => $"ExactMultiplyAdd({first}, {second}, {third})";

	private static string SelectExtreme( string condition, string first, string second ) => condition switch
	{
		"true" => $"min({first}, {second})",
		"false" => $"max({first}, {second})",
		_ => Select( condition, $"min({first}, {second})", $"max({first}, {second})" ),
	};

	private void EmitFunction()
	{
		string value = Modify( FloatA(), _instruction.Has( 46 ), _instruction.Has( 48 ) );
		int function = _instruction.Field( 20, 4 );
		value = function switch
		{
			0 => $"cos({value})",
			1 => $"sin({value})",
			2 => $"exp2({value})",
			3 => $"log2({value})",
			4 => $"(1.0 / {value})",
			5 => $"rsqrt({value})",
			8 => $"sqrt({value})",
			_ => null,
		};

		if ( value is null )
			Miss( $"Mufu {function}" );
		else
			WriteFloat( Clamp( value, _instruction.Has( 50 ) ) );
	}
}
