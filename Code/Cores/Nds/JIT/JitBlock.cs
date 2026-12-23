namespace Emulotl.Nds;

public struct JitLink
{
	public uint Addr;
	public bool Thumb;
	public int CodeTiming;
	public JitBlock Target;
}

public readonly record struct JitOp( string Step, ulong A, ulong B );

public sealed class JitBlock
{
	public const int MaxLength = 32;
	public const int Lookahead = 3;

	public uint Num;
	public uint StartAddr;
	public bool Thumb;
	public int CodeTiming;
	public int Length;
	public uint[] Instrs;
	public JitOp[] Ops;
	public JitLink[] Links;
	public JitLink Next;

	public JitMemory Code;
	public uint CodeOffset;
	public byte[] Mem;

	public Func<ARM, long, long> Run;
	public bool Valid;
	public int Mapping;
	public bool PrivilegedOnly;

	public int Shift => Thumb ? 1 : 2;
	public uint AddrOf( int index ) => StartAddr + ((uint)index << Shift);

	public bool Matches()
	{
		for ( int i = 0; i < Instrs.Length; i++ )
		{
			uint offset = CodeOffset + ((uint)i << Shift);
			if ( Instrs[i] != (Thumb ? NDS.Read16( Mem, offset ) : NDS.Read32( Mem, offset )) )
				return false;
		}

		return true;
	}

	public int Key
	{
		get
		{
			HashCode hash = new();
			hash.Add( Num );
			hash.Add( StartAddr );
			hash.Add( Thumb );
			hash.Add( CodeTiming );
			foreach ( uint instr in Instrs )
				hash.Add( instr );
			return hash.ToHashCode();
		}
	}

	public bool SameCode( JitBlock other )
		=> Num == other.Num && StartAddr == other.StartAddr && Thumb == other.Thumb && CodeTiming == other.CodeTiming
			&& PrivilegedOnly == other.PrivilegedOnly && Ops.AsSpan().SequenceEqual( other.Ops ) && LinksMatch( other );

	private bool LinksMatch( JitBlock other )
	{
		if ( Links.Length != other.Links.Length )
			return false;

		for ( int i = 0; i < Links.Length; i++ )
		{
			if ( Links[i].Addr != other.Links[i].Addr || Links[i].Thumb != other.Links[i].Thumb || Links[i].CodeTiming != other.Links[i].CodeTiming )
				return false;
		}

		return true;
	}
}
