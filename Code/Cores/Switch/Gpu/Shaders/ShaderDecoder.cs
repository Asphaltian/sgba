namespace Emulotl.Switch;

public static class ShaderDecoder
{
	private const int KeyBits = 16;

	private static readonly (ShaderOperation Operation, OperandForm Form)[] _table = Build();

	public static ShaderInstruction Decode( int address, ulong bits )
	{
		(ShaderOperation operation, OperandForm form) = _table[(int)(bits >> 64 - KeyBits)];
		return new ShaderInstruction( address, bits, operation, form );
	}

	private static (ShaderOperation, OperandForm)[] Build()
	{
		List<(string Pattern, ShaderOperation Operation, OperandForm Form)> entries = new();

		void One( ShaderOperation operation, string pattern, OperandForm form = OperandForm.None ) => entries.Add( (pattern, operation, form) );

		void Three( ShaderOperation operation, string register, string immediate, string uniform )
		{
			One( operation, register, OperandForm.Register );
			One( operation, immediate, OperandForm.Immediate );
			One( operation, uniform, OperandForm.Uniform );
		}

		void Four( ShaderOperation operation, string register, string immediate, string uniform, string third )
		{
			Three( operation, register, immediate, uniform );
			One( operation, third, OperandForm.UniformThird );
		}

		One( ShaderOperation.Al2p, "1110111110100" );
		One( ShaderOperation.Ald, "1110111111011" );
		One( ShaderOperation.Ast, "1110111111110" );
		One( ShaderOperation.Atom, "11101101" );
		One( ShaderOperation.Atoms, "11101100" );
		One( ShaderOperation.Bar, "1111000010101" );
		Three( ShaderOperation.Bfe, "0101110000000", "0011100x00000", "0100110000000" );
		Four( ShaderOperation.Bfi, "0101101111110", "0011011x11110", "0100101111110", "0101001111110" );
		One( ShaderOperation.Bra, "111000100100" );
		One( ShaderOperation.Brk, "111000110100" );
		One( ShaderOperation.Brx, "111000100101" );
		One( ShaderOperation.Cal, "111000100110" );
		One( ShaderOperation.Cont, "111000110101" );
		One( ShaderOperation.Cset, "0101000010011" );
		One( ShaderOperation.Csetp, "0101000010100" );
		Three( ShaderOperation.Dadd, "0101110001110", "0011100x01110", "0100110001110" );
		One( ShaderOperation.Depbar, "1111000011110" );
		Four( ShaderOperation.Dfma, "010110110111", "0011011x0111", "010010110111", "010100110111" );
		Three( ShaderOperation.Dmnmx, "0101110001010", "0011100x01010", "0100110001010" );
		Three( ShaderOperation.Dmul, "0101110010000", "0011100x10000", "0100110010000" );
		Three( ShaderOperation.Dset, "010110010", "0011001x0", "010010010" );
		Three( ShaderOperation.Dsetp, "010110111000", "0011011x1000", "010010111000" );
		One( ShaderOperation.Exit, "111000110000" );
		Three( ShaderOperation.F2f, "0101110010101", "0011100x10101", "0100110010101" );
		Three( ShaderOperation.F2i, "0101110010110", "0011100x10110", "0100110010110" );
		Three( ShaderOperation.Fadd, "0101110001011", "0011100x01011", "0100110001011" );
		One( ShaderOperation.Fadd32, "000010" );
		Four( ShaderOperation.Fcmp, "010110111010", "0011011x1010", "010010111010", "010100111010" );
		Four( ShaderOperation.Ffma, "010110011", "0011001x1", "010010011", "010100011" );
		One( ShaderOperation.Ffma32, "000011" );
		Three( ShaderOperation.Flo, "0101110000110", "0011100x00110", "0100110000110" );
		Three( ShaderOperation.Fmnmx, "0101110001100", "0011100x01100", "0100110001100" );
		Three( ShaderOperation.Fmul, "0101110001101", "0011100x01101", "0100110001101" );
		One( ShaderOperation.Fmul32, "00011110" );
		Three( ShaderOperation.Fset, "01011000", "0011000", "01001000" );
		Three( ShaderOperation.Fsetp, "010110111011", "0011011x1011", "010010111011" );
		One( ShaderOperation.Fswzadd, "0101000011111" );
		Three( ShaderOperation.Hadd2, "0101110100010", "0111101x0", "0111101x1" );
		One( ShaderOperation.Hadd2Wide, "0010110" );
		Four( ShaderOperation.Hfma2, "0101110100000", "01110xxx0", "01110xxx1", "01100xxx1" );
		One( ShaderOperation.Hfma2Wide, "0010100" );
		Three( ShaderOperation.Hmul2, "0101110100001", "0111100x0", "0111100x1" );
		One( ShaderOperation.Hmul2Wide, "0010101" );
		Three( ShaderOperation.Hset2, "0101110100011", "0111110x0", "0111110x1" );
		Three( ShaderOperation.Hsetp2, "0101110100100", "0111111x0", "0111111x1" );
		Three( ShaderOperation.I2f, "0101110010111", "0011100x10111", "0100110010111" );
		Three( ShaderOperation.I2i, "0101110011100", "0011100x11100", "0100110011100" );
		Three( ShaderOperation.Iadd, "0101110000010", "0011100x00010", "0100110000010" );
		One( ShaderOperation.Iadd32, "0001110" );
		Three( ShaderOperation.Iadd3, "010111001100", "0011100x1100", "010011001100" );
		Four( ShaderOperation.Icmp, "010110110100", "0011011x0100", "010010110100", "010100110100" );
		Four( ShaderOperation.Imad, "010110100", "0011010x0", "010010100", "010100100" );
		One( ShaderOperation.Imad32, "000100" );
		Three( ShaderOperation.Imnmx, "0101110000100", "0011100x00100", "0100110000100" );
		Three( ShaderOperation.Imul, "0101110000111", "0011100x00111", "0100110000111" );
		One( ShaderOperation.Imul32, "00011111" );
		One( ShaderOperation.Ipa, "11100000" );
		One( ShaderOperation.Isberd, "1110111111010" );
		Three( ShaderOperation.Iscadd, "0101110000011", "0011100x00011", "0100110000011" );
		One( ShaderOperation.Iscadd32, "000101" );
		Three( ShaderOperation.Iset, "010110110101", "0011011x0101", "010010110101" );
		Three( ShaderOperation.Isetp, "010110110110", "0011011x0110", "010010110110" );
		One( ShaderOperation.Kil, "111000110011" );
		One( ShaderOperation.Ldc, "1110111110010" );
		One( ShaderOperation.Ldg, "1110111011010" );
		One( ShaderOperation.Ldl, "1110111101000" );
		One( ShaderOperation.Lds, "1110111101001" );
		Three( ShaderOperation.Lea, "0101101111010", "0011011x11010", "0100101111010" );
		One( ShaderOperation.LeaHi, "0101101111011", OperandForm.Register );
		One( ShaderOperation.LeaHi, "000110", OperandForm.Uniform );
		Three( ShaderOperation.Lop, "0101110001000", "0011100x01000", "0100110001000" );
		Three( ShaderOperation.Lop3, "0101101111100", "001111", "0000001" );
		One( ShaderOperation.Lop32, "000001" );
		One( ShaderOperation.Membar, "1110111110011" );
		Three( ShaderOperation.Mov, "0101110010011", "0011100x10011", "0100110010011" );
		One( ShaderOperation.Mov32, "000000010000" );
		One( ShaderOperation.Mufu, "0101000010000" );
		One( ShaderOperation.Nop, "0101000010110" );
		Three( ShaderOperation.Out, "1111101111100", "1111011x11100", "1110101111100" );
		Three( ShaderOperation.P2r, "0101110011101", "0011100x11101", "0100110011101" );
		One( ShaderOperation.Pbk, "111000101010" );
		One( ShaderOperation.Pcnt, "111000101011" );
		Three( ShaderOperation.Popc, "0101110000001", "0011100x00001", "0100110000001" );
		One( ShaderOperation.Pset, "0101000010001" );
		One( ShaderOperation.Psetp, "0101000010010" );
		Three( ShaderOperation.R2p, "0101110011110", "0011100x11110", "0100110011110" );
		One( ShaderOperation.Red, "1110101111111" );
		One( ShaderOperation.Ret, "111000110010" );
		Three( ShaderOperation.Rro, "0101110010010", "0011100x10010", "0100110010010" );
		One( ShaderOperation.S2r, "1111000011001" );
		Three( ShaderOperation.Sel, "0101110010100", "0011100x10100", "0100110010100" );
		One( ShaderOperation.ShfLeft, "0101101111111", OperandForm.Register );
		One( ShaderOperation.ShfLeft, "0011011x11111", OperandForm.Immediate );
		One( ShaderOperation.ShfRight, "0101110011111", OperandForm.Register );
		One( ShaderOperation.ShfRight, "0011100x11111", OperandForm.Immediate );
		One( ShaderOperation.Shfl, "1110111100010" );
		Three( ShaderOperation.Shl, "0101110001001", "0011100x01001", "0100110001001" );
		Three( ShaderOperation.Shr, "0101110000101", "0011100x00101", "0100110000101" );
		One( ShaderOperation.Ssy, "111000101001" );
		One( ShaderOperation.Stg, "1110111011011" );
		One( ShaderOperation.Stl, "1110111101010" );
		One( ShaderOperation.Sts, "1110111101011" );
		One( ShaderOperation.Suld, "11101011000x1" );
		One( ShaderOperation.Suld, "11101011000x0", OperandForm.Bindless );
		One( ShaderOperation.Sured, "1110101101011" );
		One( ShaderOperation.Sured, "1110101101010", OperandForm.Bindless );
		One( ShaderOperation.Sust, "11101011001x1" );
		One( ShaderOperation.Sust, "11101011001x0", OperandForm.Bindless );
		One( ShaderOperation.Sync, "1111000011111" );
		One( ShaderOperation.Tex, "11000" );
		One( ShaderOperation.Tex, "1101111010", OperandForm.Bindless );
		One( ShaderOperation.Texs, "1101100" );
		One( ShaderOperation.Texs, "1101000", OperandForm.Half );
		One( ShaderOperation.Tld, "11011100" );
		One( ShaderOperation.Tld, "11011101", OperandForm.Bindless );
		One( ShaderOperation.Tlds, "1101101" );
		One( ShaderOperation.Tlds, "1101001", OperandForm.Half );
		One( ShaderOperation.Tld4, "110010" );
		One( ShaderOperation.Tld4, "1101111011", OperandForm.Bindless );
		One( ShaderOperation.Tld4s, "1101111100" );
		One( ShaderOperation.Tld4s, "1101111110", OperandForm.Half );
		One( ShaderOperation.Tmml, "1101111101011" );
		One( ShaderOperation.Tmml, "1101111101100", OperandForm.Bindless );
		One( ShaderOperation.Txd, "110111100" );
		One( ShaderOperation.Txd, "1101111001", OperandForm.Bindless );
		One( ShaderOperation.Txq, "1101111101001" );
		One( ShaderOperation.Txq, "1101111101010", OperandForm.Bindless );
		One( ShaderOperation.Vmad, "01011111" );
		One( ShaderOperation.Vmnmx, "0011101" );
		One( ShaderOperation.Vote, "0101000011011" );
		One( ShaderOperation.Votevtg, "0101000011100" );
		One( ShaderOperation.Vsetp, "0101000011110" );
		Four( ShaderOperation.Xmad, "0101101100", "0011011x00", "0100111", "010100010" );

		(ShaderOperation, OperandForm)[] table = new (ShaderOperation, OperandForm)[1 << KeyBits];
		foreach ( var (pattern, operation, form) in entries.OrderBy( entry => entry.Pattern.Count( bit => bit != 'x' ) ) )
			Fill( table, pattern, operation, form );
		return table;
	}

	private static void Fill( (ShaderOperation, OperandForm)[] table, string pattern, ShaderOperation operation, OperandForm form )
	{
		int mask = 0;
		int value = 0;
		for ( int i = 0; i < pattern.Length; i++ )
		{
			int bit = 1 << KeyBits - 1 - i;
			if ( pattern[i] == 'x' )
				continue;

			mask |= bit;
			if ( pattern[i] == '1' )
				value |= bit;
		}

		for ( int key = 0; key < table.Length; key++ )
		{
			if ( (key & mask) == value )
				table[key] = (operation, form);
		}
	}
}
