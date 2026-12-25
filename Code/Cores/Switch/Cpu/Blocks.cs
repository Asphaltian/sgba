using System.Runtime.CompilerServices;
using static System.Runtime.CompilerServices.MethodImplOptions;

namespace Emulotl.Switch;

public interface IBlock
{
	static abstract int Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i );
}

public interface IEntry
{
	static abstract int Run( ArmThread t, ulong[] x, ulong[] v, int at, ref Frame i );
}

public struct Entry<B> : IEntry where B : struct, IBlock
{
	[MethodImpl( AggressiveInlining )]
	public static int Run( ArmThread t, ulong[] x, ulong[] v, int at, ref Frame i ) => B.Run( t, x, v, ref i );
}

public struct Leave<K, C> : IBlock where K : struct, IConst where C : struct, IConst
{
	[MethodImpl( AggressiveInlining )]
	public static int Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		t.Left -= (long)C.Value;
		return (int)K.Value;
	}
}

public struct LeaveTo<K, C> : IBlock where K : struct, IConst where C : struct, IConst
{
	[MethodImpl( AggressiveInlining )]
	public static int Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		t.Left -= (long)C.Value;
		t.PC = K.Value;
		return Region.Leave;
	}
}

public struct CallThen<A, C, K, N, B> : IBlock where A : struct, IOp where C : struct, IConst where K : struct, IConst where N : struct, IConst where B : struct, IBlock
{
	[MethodImpl( AggressiveInlining )]
	public static int Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		A.Run( t, x, v, ref i );
		t.Left -= (long)C.Value;
		return CodeRunner.Call( t, K.Value, (int)N.Value ) ? B.Run( t, x, v, ref i ) : Region.Leave;
	}
}

public struct CallInlineThen<A, C, K, N, B> : IBlock where A : struct, IOp where C : struct, IConst where K : struct, IConst where N : struct, IConst where B : struct, IBlock
{
	[MethodImpl( AggressiveInlining )]
	public static int Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		A.Run( t, x, v, ref i );
		t.Left -= (long)C.Value;
		return CodeRunner.CallInline( t, K.Value, (int)N.Value ) ? B.Run( t, x, v, ref i ) : Region.Leave;
	}
}

public struct Apart<B> : IBlock, ISeparate where B : struct, IBlock
{
	[MethodImpl( AggressiveInlining )]
	public static int Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i ) => Enter( t, x, v );

	[MethodImpl( AggressiveOptimization | NoInlining )]
	private static int Enter( ArmThread t, ulong[] x, ulong[] v )
	{
		if ( x.Length != ArmThread.RegisterCount || v.Length != ArmThread.VectorWords )
			return Region.Leave;

		Frame none = default;
		return B.Run( t, x, v, ref none );
	}

	[MethodImpl( AggressiveInlining )]
	public static void Prepare( ulong[] none ) => Enter( null, none, none );
}

public struct Loop<B, H, E, L, Q, P> : IBlock, ISeparate
	where B : struct, IBlock where H : struct, IConst where E : struct, IOp where L : struct, IOp where Q : struct, ICondition where P : struct, IBlock
{
	[MethodImpl( AggressiveInlining )]
	public static int Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i ) => Enter( t, x, v );

	[MethodImpl( AggressiveOptimization | NoInlining )]
	private static int Enter( ArmThread t, ulong[] x, ulong[] v )
	{
		if ( x.Length != ArmThread.RegisterCount || v.Length != ArmThread.VectorWords )
			return Region.Leave;

		Frame none = default;
		if ( !Q.Holds( t, x, v, ref none ) )
			return P.Run( t, x, v, ref none );

		Frame held = default;
		E.Run( t, x, v, ref held );
		int at;
		do
			at = B.Run( t, x, v, ref held );
		while ( at == (int)H.Value && t.Left > 0 );
		L.Run( t, x, v, ref held );
		return at;
	}

	[MethodImpl( AggressiveInlining )]
	public static void Prepare( ulong[] none ) => Enter( null, none, none );
}

public struct NoBlock : IBlock, IEntry
{
	[MethodImpl( AggressiveInlining )]
	public static int Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i ) => Region.Leave;

	[MethodImpl( AggressiveInlining )]
	public static int Run( ArmThread t, ulong[] x, ulong[] v, int at, ref Frame i ) => Region.Leave;
}

public struct Entries<K, A, B, C, D> : IEntry where K : struct, IConst where A : struct, IBlock where B : struct, IBlock where C : struct, IBlock where D : struct, IBlock
{
	[MethodImpl( AggressiveInlining )]
	public static int Run( ArmThread t, ulong[] x, ulong[] v, int at, ref Frame i )
	{
		if ( at < (int)K.Value + 2 )
			return at == (int)K.Value ? A.Run( t, x, v, ref i ) : B.Run( t, x, v, ref i );
		return at == (int)K.Value + 2 ? C.Run( t, x, v, ref i ) : D.Run( t, x, v, ref i );
	}
}

public struct EntryGroup1<K, A, B, C, D> : IEntry where K : struct, IConst where A : struct, IEntry where B : struct, IEntry where C : struct, IEntry where D : struct, IEntry
{
	private const int Span = 4;

	[MethodImpl( AggressiveInlining )]
	public static int Run( ArmThread t, ulong[] x, ulong[] v, int at, ref Frame i )
	{
		if ( at < (int)K.Value + 2 * Span )
			return at < (int)K.Value + Span ? A.Run( t, x, v, at, ref i ) : B.Run( t, x, v, at, ref i );
		return at < (int)K.Value + 3 * Span ? C.Run( t, x, v, at, ref i ) : D.Run( t, x, v, at, ref i );
	}
}

public struct EntryGroup2<K, A, B, C, D> : IEntry where K : struct, IConst where A : struct, IEntry where B : struct, IEntry where C : struct, IEntry where D : struct, IEntry
{
	private const int Span = 16;

	[MethodImpl( AggressiveInlining )]
	public static int Run( ArmThread t, ulong[] x, ulong[] v, int at, ref Frame i )
	{
		if ( at < (int)K.Value + 2 * Span )
			return at < (int)K.Value + Span ? A.Run( t, x, v, at, ref i ) : B.Run( t, x, v, at, ref i );
		return at < (int)K.Value + 3 * Span ? C.Run( t, x, v, at, ref i ) : D.Run( t, x, v, at, ref i );
	}
}

public struct EntryGroup3<K, A, B, C, D> : IEntry where K : struct, IConst where A : struct, IEntry where B : struct, IEntry where C : struct, IEntry where D : struct, IEntry
{
	private const int Span = 64;

	[MethodImpl( AggressiveInlining )]
	public static int Run( ArmThread t, ulong[] x, ulong[] v, int at, ref Frame i )
	{
		if ( at < (int)K.Value + 2 * Span )
			return at < (int)K.Value + Span ? A.Run( t, x, v, at, ref i ) : B.Run( t, x, v, at, ref i );
		return at < (int)K.Value + 3 * Span ? C.Run( t, x, v, at, ref i ) : D.Run( t, x, v, at, ref i );
	}
}

public struct Next1<A, B> : IBlock where A : struct, IOp where B : struct, IBlock
{
	[MethodImpl( AggressiveInlining )]
	public static int Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		A.Run( t, x, v, ref i );
		return B.Run( t, x, v, ref i );
	}
}

public struct Next2<A, B> : IBlock where A : struct, IOp where B : struct, IBlock
{
	[MethodImpl( AggressiveInlining )]
	public static int Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		A.Run( t, x, v, ref i );
		return B.Run( t, x, v, ref i );
	}
}

public struct Next3<A, B> : IBlock where A : struct, IOp where B : struct, IBlock
{
	[MethodImpl( AggressiveInlining )]
	public static int Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		A.Run( t, x, v, ref i );
		return B.Run( t, x, v, ref i );
	}
}

public struct Next4<A, B> : IBlock where A : struct, IOp where B : struct, IBlock
{
	[MethodImpl( AggressiveInlining )]
	public static int Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		A.Run( t, x, v, ref i );
		return B.Run( t, x, v, ref i );
	}
}

public struct Next5<A, B> : IBlock where A : struct, IOp where B : struct, IBlock
{
	[MethodImpl( AggressiveInlining )]
	public static int Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		A.Run( t, x, v, ref i );
		return B.Run( t, x, v, ref i );
	}
}

public struct Next6<A, B> : IBlock where A : struct, IOp where B : struct, IBlock
{
	[MethodImpl( AggressiveInlining )]
	public static int Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		A.Run( t, x, v, ref i );
		return B.Run( t, x, v, ref i );
	}
}

public struct Next7<A, B> : IBlock where A : struct, IOp where B : struct, IBlock
{
	[MethodImpl( AggressiveInlining )]
	public static int Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		A.Run( t, x, v, ref i );
		return B.Run( t, x, v, ref i );
	}
}

public struct Next8<A, B> : IBlock where A : struct, IOp where B : struct, IBlock
{
	[MethodImpl( AggressiveInlining )]
	public static int Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		A.Run( t, x, v, ref i );
		return B.Run( t, x, v, ref i );
	}
}

public struct Fork1<A, Q, B, E> : IBlock where A : struct, IOp where Q : struct, ICondition where B : struct, IBlock where E : struct, IBlock
{
	[MethodImpl( AggressiveInlining )]
	public static int Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		A.Run( t, x, v, ref i );
		return Q.Holds( t, x, v, ref i ) ? B.Run( t, x, v, ref i ) : E.Run( t, x, v, ref i );
	}
}

public struct Fork2<A, Q, B, E> : IBlock where A : struct, IOp where Q : struct, ICondition where B : struct, IBlock where E : struct, IBlock
{
	[MethodImpl( AggressiveInlining )]
	public static int Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		A.Run( t, x, v, ref i );
		return Q.Holds( t, x, v, ref i ) ? B.Run( t, x, v, ref i ) : E.Run( t, x, v, ref i );
	}
}

public struct Fork3<A, Q, B, E> : IBlock where A : struct, IOp where Q : struct, ICondition where B : struct, IBlock where E : struct, IBlock
{
	[MethodImpl( AggressiveInlining )]
	public static int Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		A.Run( t, x, v, ref i );
		return Q.Holds( t, x, v, ref i ) ? B.Run( t, x, v, ref i ) : E.Run( t, x, v, ref i );
	}
}

public struct Fork4<A, Q, B, E> : IBlock where A : struct, IOp where Q : struct, ICondition where B : struct, IBlock where E : struct, IBlock
{
	[MethodImpl( AggressiveInlining )]
	public static int Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		A.Run( t, x, v, ref i );
		return Q.Holds( t, x, v, ref i ) ? B.Run( t, x, v, ref i ) : E.Run( t, x, v, ref i );
	}
}

public struct Fork5<A, Q, B, E> : IBlock where A : struct, IOp where Q : struct, ICondition where B : struct, IBlock where E : struct, IBlock
{
	[MethodImpl( AggressiveInlining )]
	public static int Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		A.Run( t, x, v, ref i );
		return Q.Holds( t, x, v, ref i ) ? B.Run( t, x, v, ref i ) : E.Run( t, x, v, ref i );
	}
}

public struct Fork6<A, Q, B, E> : IBlock where A : struct, IOp where Q : struct, ICondition where B : struct, IBlock where E : struct, IBlock
{
	[MethodImpl( AggressiveInlining )]
	public static int Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		A.Run( t, x, v, ref i );
		return Q.Holds( t, x, v, ref i ) ? B.Run( t, x, v, ref i ) : E.Run( t, x, v, ref i );
	}
}

public struct Fork7<A, Q, B, E> : IBlock where A : struct, IOp where Q : struct, ICondition where B : struct, IBlock where E : struct, IBlock
{
	[MethodImpl( AggressiveInlining )]
	public static int Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		A.Run( t, x, v, ref i );
		return Q.Holds( t, x, v, ref i ) ? B.Run( t, x, v, ref i ) : E.Run( t, x, v, ref i );
	}
}

public struct Fork8<A, Q, B, E> : IBlock where A : struct, IOp where Q : struct, ICondition where B : struct, IBlock where E : struct, IBlock
{
	[MethodImpl( AggressiveInlining )]
	public static int Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		A.Run( t, x, v, ref i );
		return Q.Holds( t, x, v, ref i ) ? B.Run( t, x, v, ref i ) : E.Run( t, x, v, ref i );
	}
}

public struct Meet1<A, K, B> : IBlock where A : struct, IBlock where K : struct, IConst where B : struct, IBlock
{
	[MethodImpl( AggressiveInlining )]
	public static int Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		int at = A.Run( t, x, v, ref i );
		return at == (int)K.Value ? B.Run( t, x, v, ref i ) : at;
	}
}

public struct Meet2<A, K, B> : IBlock where A : struct, IBlock where K : struct, IConst where B : struct, IBlock
{
	[MethodImpl( AggressiveInlining )]
	public static int Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		int at = A.Run( t, x, v, ref i );
		return at == (int)K.Value ? B.Run( t, x, v, ref i ) : at;
	}
}

public struct Meet3<A, K, B> : IBlock where A : struct, IBlock where K : struct, IConst where B : struct, IBlock
{
	[MethodImpl( AggressiveInlining )]
	public static int Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		int at = A.Run( t, x, v, ref i );
		return at == (int)K.Value ? B.Run( t, x, v, ref i ) : at;
	}
}

public struct Meet4<A, K, B> : IBlock where A : struct, IBlock where K : struct, IConst where B : struct, IBlock
{
	[MethodImpl( AggressiveInlining )]
	public static int Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		int at = A.Run( t, x, v, ref i );
		return at == (int)K.Value ? B.Run( t, x, v, ref i ) : at;
	}
}

public struct Meet5<A, K, B> : IBlock where A : struct, IBlock where K : struct, IConst where B : struct, IBlock
{
	[MethodImpl( AggressiveInlining )]
	public static int Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		int at = A.Run( t, x, v, ref i );
		return at == (int)K.Value ? B.Run( t, x, v, ref i ) : at;
	}
}

public struct Meet6<A, K, B> : IBlock where A : struct, IBlock where K : struct, IConst where B : struct, IBlock
{
	[MethodImpl( AggressiveInlining )]
	public static int Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		int at = A.Run( t, x, v, ref i );
		return at == (int)K.Value ? B.Run( t, x, v, ref i ) : at;
	}
}

public struct Meet7<A, K, B> : IBlock where A : struct, IBlock where K : struct, IConst where B : struct, IBlock
{
	[MethodImpl( AggressiveInlining )]
	public static int Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		int at = A.Run( t, x, v, ref i );
		return at == (int)K.Value ? B.Run( t, x, v, ref i ) : at;
	}
}

public struct Meet8<A, K, B> : IBlock where A : struct, IBlock where K : struct, IConst where B : struct, IBlock
{
	[MethodImpl( AggressiveInlining )]
	public static int Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		int at = A.Run( t, x, v, ref i );
		return at == (int)K.Value ? B.Run( t, x, v, ref i ) : at;
	}
}

public struct Cycle1<B, K> : IBlock where B : struct, IBlock where K : struct, IConst
{
	[MethodImpl( AggressiveInlining )]
	public static int Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		int at;
		do
			at = B.Run( t, x, v, ref i );
		while ( at == (int)K.Value && t.Left > 0 );
		return at;
	}
}

public struct Cycle2<B, K> : IBlock where B : struct, IBlock where K : struct, IConst
{
	[MethodImpl( AggressiveInlining )]
	public static int Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		int at;
		do
			at = B.Run( t, x, v, ref i );
		while ( at == (int)K.Value && t.Left > 0 );
		return at;
	}
}

public struct Cycle3<B, K> : IBlock where B : struct, IBlock where K : struct, IConst
{
	[MethodImpl( AggressiveInlining )]
	public static int Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		int at;
		do
			at = B.Run( t, x, v, ref i );
		while ( at == (int)K.Value && t.Left > 0 );
		return at;
	}
}

public struct Cycle4<B, K> : IBlock where B : struct, IBlock where K : struct, IConst
{
	[MethodImpl( AggressiveInlining )]
	public static int Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		int at;
		do
			at = B.Run( t, x, v, ref i );
		while ( at == (int)K.Value && t.Left > 0 );
		return at;
	}
}

public struct Cycle5<B, K> : IBlock where B : struct, IBlock where K : struct, IConst
{
	[MethodImpl( AggressiveInlining )]
	public static int Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		int at;
		do
			at = B.Run( t, x, v, ref i );
		while ( at == (int)K.Value && t.Left > 0 );
		return at;
	}
}

public struct Cycle6<B, K> : IBlock where B : struct, IBlock where K : struct, IConst
{
	[MethodImpl( AggressiveInlining )]
	public static int Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		int at;
		do
			at = B.Run( t, x, v, ref i );
		while ( at == (int)K.Value && t.Left > 0 );
		return at;
	}
}

public struct Cycle7<B, K> : IBlock where B : struct, IBlock where K : struct, IConst
{
	[MethodImpl( AggressiveInlining )]
	public static int Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		int at;
		do
			at = B.Run( t, x, v, ref i );
		while ( at == (int)K.Value && t.Left > 0 );
		return at;
	}
}

public struct Cycle8<B, K> : IBlock where B : struct, IBlock where K : struct, IConst
{
	[MethodImpl( AggressiveInlining )]
	public static int Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		int at;
		do
			at = B.Run( t, x, v, ref i );
		while ( at == (int)K.Value && t.Left > 0 );
		return at;
	}
}
