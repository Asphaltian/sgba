using System.Runtime.CompilerServices;
using static System.Runtime.CompilerServices.MethodImplOptions;

namespace Emulotl.Switch;

public struct Quad<A, B, C, D> : IOp where A : struct, IOp where B : struct, IOp where C : struct, IOp where D : struct, IOp
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		A.Run( t, x, v, ref i );
		B.Run( t, x, v, ref i );
		if ( typeof( C ) != typeof( Nothing ) )
			C.Run( t, x, v, ref i );
		if ( typeof( D ) != typeof( Nothing ) )
			D.Run( t, x, v, ref i );
	}
}

public struct Both1<A, B> : IOp where A : struct, IOp where B : struct, IOp
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		A.Run( t, x, v, ref i );
		B.Run( t, x, v, ref i );
	}
}

public struct Both2<A, B> : IOp where A : struct, IOp where B : struct, IOp
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		A.Run( t, x, v, ref i );
		B.Run( t, x, v, ref i );
	}
}

public struct Both3<A, B> : IOp where A : struct, IOp where B : struct, IOp
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		A.Run( t, x, v, ref i );
		B.Run( t, x, v, ref i );
	}
}

public struct Both4<A, B> : IOp where A : struct, IOp where B : struct, IOp
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		A.Run( t, x, v, ref i );
		B.Run( t, x, v, ref i );
	}
}

public struct Both5<A, B> : IOp where A : struct, IOp where B : struct, IOp
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		A.Run( t, x, v, ref i );
		B.Run( t, x, v, ref i );
	}
}

public struct Both6<A, B> : IOp where A : struct, IOp where B : struct, IOp
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		A.Run( t, x, v, ref i );
		B.Run( t, x, v, ref i );
	}
}

public struct Both7<A, B> : IOp where A : struct, IOp where B : struct, IOp
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		A.Run( t, x, v, ref i );
		B.Run( t, x, v, ref i );
	}
}

public struct QuadGroup<A, B, C, D> : IOp where A : struct, IOp where B : struct, IOp where C : struct, IOp where D : struct, IOp
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		A.Run( t, x, v, ref i );
		B.Run( t, x, v, ref i );
		if ( typeof( C ) != typeof( Nothing ) )
			C.Run( t, x, v, ref i );
		if ( typeof( D ) != typeof( Nothing ) )
			D.Run( t, x, v, ref i );
	}
}

public interface ISeparate
{
	static abstract void Prepare( ulong[] none );
}

public struct NoPart : ISeparate
{
	[MethodImpl( AggressiveInlining )]
	public static void Prepare( ulong[] none ) { }
}

public abstract class Parts
{
	public abstract void Prepare();
}

public sealed class Parts<A, B, C, D> : Parts where A : struct, ISeparate where B : struct, ISeparate where C : struct, ISeparate where D : struct, ISeparate
{
	public override void Prepare()
	{
		ulong[] none = [];
		A.Prepare( none );
		B.Prepare( none );
		C.Prepare( none );
		D.Prepare( none );
	}
}

public struct Section<A> : IOp, ISeparate where A : struct, IOp
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i ) => Enter( t, x, v );

	[MethodImpl( AggressiveOptimization | NoInlining )]
	private static void Enter( ArmThread t, ulong[] x, ulong[] v )
	{
		if ( x.Length != ArmThread.RegisterCount || v.Length != ArmThread.VectorWords )
			return;

		Frame none = default;
		A.Run( t, x, v, ref none );
	}

	[MethodImpl( AggressiveInlining )]
	public static void Prepare( ulong[] none ) => Enter( null, none, none );
}

public struct RunShared<K> : IOp where K : struct, IConst
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		ref Inst inst = ref t.Shared[(int)K.Value];
		inst.Op.Run( t, ref inst );
	}
}

public abstract class Region
{
	public const int Leave = -1;

	public readonly Action<ArmThread, int> Enter;

	public (int Place, Inst Inst)[] Shared;
	public Parts[] Parts;
	public ulong[] Targets;
	public BasicBlock[] Blocks;
	public int Entries;
	public bool IsHot;
	public int Samples;

	protected Region()
	{
		Enter = Run;
	}

	public void Prepare()
	{
		foreach ( Parts parts in Parts )
			parts.Prepare();
		Parts = null;
		Run( null, 0 );
	}

	protected abstract void Run( ArmThread t, int at );
}

public sealed class Region<B, E> : Region where B : struct, IEntry where E : struct, IConst
{
	[MethodImpl( AggressiveOptimization | NoInlining )]
	protected override void Run( ArmThread t, int at )
	{
		if ( t == null )
			return;

		ulong[] x = t.X;
		ulong[] v = t.V;
		if ( x.Length != ArmThread.RegisterCount || v.Length != ArmThread.VectorWords )
			return;

		Frame none = default;
		do
			at = B.Run( t, x, v, at, ref none );
		while ( (uint)at < (uint)E.Value && t.Left > 0 );

		if ( at >= 0 )
			t.PC = Targets[at];
		if ( t.Left <= 0 )
			t.Interrupted ??= this;
	}
}
