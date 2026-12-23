namespace Emulotl.Nds;

public struct Vertex
{
	public int Px, Py, Pz, Pw;
	public int Cr, Cg, Cb;
	public short Tu, Tv;

	public bool Clipped;

	public int Fx, Fy;
	public int Fcr, Fcg, Fcb;
	public int Hx, Hy;

	public readonly int GetPos( int i ) => i switch { 0 => Px, 1 => Py, 2 => Pz, _ => Pw };
	public void SetPos( int i, int v ) { switch ( i ) { case 0: Px = v; break; case 1: Py = v; break; case 2: Pz = v; break; default: Pw = v; break; } }

	public void DoSavestate( Savestate file )
	{
		file.Var( ref Px );
		file.Var( ref Py );
		file.Var( ref Pz );
		file.Var( ref Pw );
		file.Var( ref Cr );
		file.Var( ref Cg );
		file.Var( ref Cb );
		file.Var( ref Tu );
		file.Var( ref Tv );

		file.Var( ref Clipped );

		file.Var( ref Fx );
		file.Var( ref Fy );
		file.Var( ref Fcr );
		file.Var( ref Fcg );
		file.Var( ref Fcb );
		file.Var( ref Hx );
		file.Var( ref Hy );
	}
}

public sealed class Polygon
{
	public int[] Vertices = new int[10];
	public uint NumVertices;

	public int[] FinalZ = new int[10];
	public int[] FinalW = new int[10];
	public bool WBuffer;

	public uint Attr;
	public uint TexParam;
	public uint TexPalette;

	public bool Degenerate;

	public bool FacingView;
	public bool Translucent;

	public bool IsShadowMask;
	public bool IsShadow;

	public int Type;

	public uint VTop, VBottom;
	public int YTop, YBottom;
	public int XTop, XBottom;

	public uint SortKey;
}
