namespace Emulotl.Switch;

public sealed partial class ShaderTranslator
{
	private const int SignedPart = 8;

	private bool EmitVideo()
	{
		switch ( _instruction.Operation )
		{
			case ShaderOperation.Vmad:
				EmitVideoMultiply();
				return true;
			case ShaderOperation.Vsetp:
				EmitVideoComparison();
				return true;
			default:
				return false;
		}
	}

	private int FirstPart => _instruction.Field( 36, 3 ) | (_instruction.Has( 48 ) ? SignedPart : 0);

	private int SecondPart => _instruction.Field( 28, 3 ) | (_instruction.Has( 49 ) ? SignedPart : 0);

	private string VideoSecond()
	{
		if ( _instruction.Has( 50 ) )
			return Extract( Register( _instruction.Rb ), SecondPart );

		int value = _instruction.Field( 20, 16 );
		return Number( (uint)((SecondPart & SignedPart) != 0 ? (short)value : value) );
	}

	private static string Extract( string value, int part )
	{
		const int FirstHalf = 4;
		const int Whole = 6;

		int kind = part & ~SignedPart;
		if ( kind >= Whole )
			return value;

		int width = kind < FirstHalf ? 8 : 16;
		int shift = kind < FirstHalf ? kind * 8 : (kind - FirstHalf) * 16;
		return (part & SignedPart) != 0
			? $"uint(int({value} << {32 - width - shift}) >> {32 - width})"
			: $"({value} >> {shift} & {(1 << width) - 1}u)";
	}

	private void EmitVideoMultiply()
	{
		const int NegatedAddend = 1;
		const int NegatedProduct = 2;
		const int Rounded = 3;

		ShaderInstruction op = _instruction;
		if ( op.Field( 51, 2 ) != 0 || op.Has( 55 ) || op.Has( FlagBit ) )
		{
			Miss( "Scaled video multiplication" );
			return;
		}

		int mode = op.Field( 53, 2 );
		string product = $"{Extract( Register( op.Ra ), FirstPart )} * {VideoSecond()}";
		string addend = Negate( Register( op.Rc ), mode == NegatedAddend );
		Write( op.Rd, $"{Negate( $"({product})", mode == NegatedProduct )} + {addend}{(mode == Rounded ? " + 1u" : "")}" );
	}

	private void EmitVideoComparison()
	{
		const int Whole = 6;

		bool isSigned = ((FirstPart | SecondPart) & SignedPart) != 0;
		bool isMixed = ((FirstPart ^ SecondPart) & SignedPart) != 0;
		if ( isMixed && ((FirstPart & Whole) == Whole || (SecondPart & Whole) == Whole) )
			Miss( "Video comparison of different signs" );

		int condition = _instruction.Field( 43, 2 ) | _instruction.Field( 47, 1 ) << 2;
		WritePredicates( CompareIntegers( condition, Extract( Register( _instruction.Ra ), FirstPart ), VideoSecond(), isSigned, false ) );
	}
}
