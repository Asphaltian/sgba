namespace Emulotl.Switch;

public enum ShaderOperation : byte
{
	None,
	Al2p, Ald, Ast, Atom, Atoms, Bar, Bfe, Bfi, Bra, Brk, Brx, Cal, Cont, Cset, Csetp,
	Dadd, Depbar, Dfma, Dmnmx, Dmul, Dset, Dsetp, Exit, F2f, F2i,
	Fadd, Fadd32, Fcmp, Ffma, Ffma32, Flo, Fmnmx, Fmul, Fmul32, Fset, Fsetp, Fswzadd,
	Hadd2, Hadd2Wide, Hfma2, Hfma2Wide, Hmul2, Hmul2Wide, Hset2, Hsetp2,
	I2f, I2i, Iadd, Iadd32, Iadd3, Icmp, Imad, Imad32, Imnmx, Imul, Imul32, Ipa, Iscadd, Iscadd32, Iset, Isetp, Isberd,
	Kil, Ldc, Ldg, Ldl, Lds, Lea, LeaHi, Lop, Lop3, Lop32, Membar, Mov, Mov32, Mufu, Nop,
	Out, P2r, Pbk, Pcnt, Popc, Pset, Psetp, R2p, Red, Ret, Rro, S2r, Sel, ShfLeft, ShfRight, Shfl, Shl, Shr, Ssy, Stg, Stl, Sts,
	Suld, Sured, Sust, Sync, Tex, Texs, Tld, Tlds, Tld4, Tld4s, Tmml, Txd, Txq,
	Vmad, Vmnmx, Vote, Votevtg, Vsetp, Xmad,
}

public enum OperandForm : byte
{
	None,
	Register,
	Immediate,
	Uniform,
	UniformThird,
	Bindless,
	Half,
}

public readonly record struct ShaderInstruction( int Address, ulong Bits, ShaderOperation Operation, OperandForm Form )
{
	public const int Size = 8;
	public const int ZeroRegister = 255;
	public const int TruePredicate = 7;

	public int Field( int start, int length ) => (int)(Bits >> start & (1ul << length) - 1);

	public bool Has( int bit ) => (Bits >> bit & 1) != 0;

	public int Rd => Field( 0, 8 );
	public int Ra => Field( 8, 8 );
	public int Rb => Field( 20, 8 );
	public int Rc => Field( 39, 8 );
	public int Predicate => Field( 16, 3 );
	public bool IsPredicateInverted => Has( 19 );
	public bool IsConditional => Predicate != TruePredicate || IsPredicateInverted;
	public uint Wide => (uint)(Bits >> 20);
	public int Immediate20 => (Has( 56 ) ? -0x80000 : 0) | Field( 20, 19 );
	public int Target => Address + Size + Offset24;

	public int Offset24 => Field( 20, 24 ) << 8 >> 8;
	public int AccessSize => Field( 48, 3 );

	public int AccessWords => AccessSize switch
	{
		5 => 2,
		> 5 => 4,
		_ => 1,
	};

	private bool WritesRegister => Operation
		is not (ShaderOperation.Ast or ShaderOperation.Stl or ShaderOperation.Sts or ShaderOperation.Stg or ShaderOperation.Red or ShaderOperation.Bar or ShaderOperation.Membar
		or ShaderOperation.Sured or ShaderOperation.Sust
		or ShaderOperation.Fsetp or ShaderOperation.Isetp or ShaderOperation.Psetp or ShaderOperation.Csetp or ShaderOperation.Hsetp2
		or ShaderOperation.Kil or ShaderOperation.Nop or ShaderOperation.Depbar);

	private bool IsLoad => Operation is ShaderOperation.Ldc or ShaderOperation.Ldg or ShaderOperation.Ldl or ShaderOperation.Lds;

	public bool Writes( int register ) => WritesRegister && register >= Rd && register < Rd + (IsLoad ? AccessWords : 1);

	public bool HasConditionOf( in ShaderInstruction other ) => Predicate == other.Predicate && IsPredicateInverted == other.IsPredicateInverted;
}
