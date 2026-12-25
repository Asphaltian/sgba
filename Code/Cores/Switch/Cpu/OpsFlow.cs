using System.Runtime.CompilerServices;
using static System.Runtime.CompilerServices.MethodImplOptions;

namespace Emulotl.Switch;

public struct Nothing : IOp
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i ) { }
}

public struct JumpTo<K> : IOp where K : struct, INumber
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i ) => t.PC = K.Of( ref i );
}

public struct JumpIf<Q, K> : IOp where Q : struct, ICondition where K : struct, INumber
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		if ( Q.Holds( t, x, v, ref i ) )
			t.PC = K.Of( ref i );
	}
}

public struct CallTo<K, R> : IOp where K : struct, INumber where R : struct, INumber
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		x[30] = R.Of( ref i );
		t.PC = K.Of( ref i );
	}
}

public struct JumpRegister<N> : IOp where N : struct, IIndex
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i ) => t.PC = N.Read( x, ref i );
}

public struct CallRegister<N, R> : IOp where N : struct, IIndex where R : struct, INumber
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		ulong target = N.Read( x, ref i );
		x[30] = R.Of( ref i );
		t.PC = target;
	}
}

public struct SupervisorCall<K, R> : IOp where K : struct, INumber where R : struct, INumber
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		t.PendingCall = (int)K.Of( ref i );
		t.PC = R.Of( ref i );
	}
}

public struct Undefined<K, R> : IShared where K : struct, INumber where R : struct, INumber
{
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i ) => throw new GuestFault( $"Undefined instruction {K.Of( ref i ):X8}", R.Of( ref i ) );
}

public interface ISystemRegister
{
	static abstract ulong Get( ArmThread t );
	static abstract void Set( ArmThread t, ulong value );
}

public struct NzcvRegister : ISystemRegister
{
	public static ulong Get( ArmThread t ) => t.Nzcv;
	public static void Set( ArmThread t, ulong value ) => t.Nzcv = (uint)value;
}

public struct FpcrRegister : ISystemRegister
{
	public static ulong Get( ArmThread t ) => t.Fpcr;
	public static void Set( ArmThread t, ulong value ) => t.Fpcr = (uint)value & 0x07FF9F00;
}

public struct FpsrRegister : ISystemRegister
{
	public static ulong Get( ArmThread t ) => t.Fpsr;
	public static void Set( ArmThread t, ulong value ) => t.Fpsr = (uint)value & 0xF800009F;
}

public struct TpidrRegister : ISystemRegister
{
	public static ulong Get( ArmThread t ) => t.TpidrEl0;
	public static void Set( ArmThread t, ulong value ) => t.TpidrEl0 = value;
}

public struct TpidrroRegister : ISystemRegister
{
	public static ulong Get( ArmThread t ) => t.TlsAddress;
	public static void Set( ArmThread t, ulong value ) { }
}

public struct CounterRegister : ISystemRegister
{
	public static ulong Get( ArmThread t ) => Kernel.ToTicks( t.Time );
	public static void Set( ArmThread t, ulong value ) { }
}

public struct FixedRegister<T> : ISystemRegister where T : struct, IConst
{
	public static ulong Get( ArmThread t ) => T.Value;
	public static void Set( ArmThread t, ulong value ) { }
}

public struct ReadSystem<R, D> : IOp where R : struct, ISystemRegister where D : struct, IIndex
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i ) => D.Write( x, ref i, R.Get( t ) );
}

public struct WriteSystem<R, D> : IOp where R : struct, ISystemRegister where D : struct, IIndex
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i ) => R.Set( t, D.Read( x, ref i ) );
}

public struct ZeroCacheLine<D> : IShared where D : struct, IIndex
{
	public const int LineSize = 64;

	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		ulong address = D.Read( x, ref i ) & ~(ulong)(LineSize - 1);
		for ( ulong offset = 0; offset < LineSize; offset += 8 )
			t.Memory.Write64( address + offset, 0 );
	}
}

public struct InvalidateCode<D, K> : IShared where D : struct, IIndex where K : struct, INumber
{
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		t.CodeWritten = D.Read( x, ref i );
		t.PC = K.Of( ref i );
	}
}
