using System.Runtime.CompilerServices;
using static System.Runtime.CompilerServices.MethodImplOptions;

namespace Emulotl.Switch;

public enum Flow : byte
{
	None,
	Jump,
	Conditional,
	Call,
	Indirect,
	Exit,
}

public struct Inst
{
	public Operation Op;
	public ulong Imm;
	public ulong Imm2;
	public byte D;
	public byte N;
	public byte M;
	public byte A;
	public Flow Flow;
	public bool ReadsFlags;
	public bool WritesFlags;
}

public interface IOp
{
	static abstract void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i );
}

public interface IShared : IOp { }

public interface IIndex
{
	static virtual bool IsHeld => false;
	static virtual int Of( ref Frame i ) => throw new NotSupportedException();
	static virtual ulong Read( ulong[] x, ref Frame i ) => throw new NotSupportedException();
	static virtual void Write( ulong[] x, ref Frame i, ulong value ) => throw new NotSupportedException();
	static virtual ulong Bits<L>( ulong[] v, ref Frame i ) where L : struct, ILane => throw new NotSupportedException();
	static virtual void SetBits( ulong[] v, ref Frame i, ulong value ) => throw new NotSupportedException();
	static virtual float Single( ulong[] v, ref Frame i ) => throw new NotSupportedException();
	static virtual void SetSingle( ulong[] v, ref Frame i, float value ) => throw new NotSupportedException();
}

public interface INumber
{
	static abstract ulong Of( ref Frame i );
}

public struct RegD : IIndex
{
	[MethodImpl( AggressiveInlining )]
	public static int Of( ref Frame i ) => i.D;

	[MethodImpl( AggressiveInlining )]
	public static ulong Read( ulong[] x, ref Frame i ) => Reg.Get( x, i.D );

	[MethodImpl( AggressiveInlining )]
	public static void Write( ulong[] x, ref Frame i, ulong value ) => Reg.Set( x, i.D, value );

	[MethodImpl( AggressiveInlining )]
	public static ulong Bits<L>( ulong[] v, ref Frame i ) where L : struct, ILane => v[i.D * 2] & L.Mask;

	[MethodImpl( AggressiveInlining )]
	public static void SetBits( ulong[] v, ref Frame i, ulong value ) => Vector.Set( v, i.D, value, 0 );

	[MethodImpl( AggressiveInlining )]
	public static float Single( ulong[] v, ref Frame i ) => Fp.F32( v[i.D * 2] );

	[MethodImpl( AggressiveInlining )]
	public static void SetSingle( ulong[] v, ref Frame i, float value ) => Vector.Set( v, i.D, Fp.Bits( value ), 0 );
}

public struct RegN : IIndex
{
	[MethodImpl( AggressiveInlining )]
	public static int Of( ref Frame i ) => i.N;

	[MethodImpl( AggressiveInlining )]
	public static ulong Read( ulong[] x, ref Frame i ) => Reg.Get( x, i.N );

	[MethodImpl( AggressiveInlining )]
	public static void Write( ulong[] x, ref Frame i, ulong value ) => Reg.Set( x, i.N, value );

	[MethodImpl( AggressiveInlining )]
	public static ulong Bits<L>( ulong[] v, ref Frame i ) where L : struct, ILane => v[i.N * 2] & L.Mask;

	[MethodImpl( AggressiveInlining )]
	public static void SetBits( ulong[] v, ref Frame i, ulong value ) => Vector.Set( v, i.N, value, 0 );

	[MethodImpl( AggressiveInlining )]
	public static float Single( ulong[] v, ref Frame i ) => Fp.F32( v[i.N * 2] );

	[MethodImpl( AggressiveInlining )]
	public static void SetSingle( ulong[] v, ref Frame i, float value ) => Vector.Set( v, i.N, Fp.Bits( value ), 0 );
}

public struct RegM : IIndex
{
	[MethodImpl( AggressiveInlining )]
	public static int Of( ref Frame i ) => i.M;

	[MethodImpl( AggressiveInlining )]
	public static ulong Read( ulong[] x, ref Frame i ) => Reg.Get( x, i.M );

	[MethodImpl( AggressiveInlining )]
	public static void Write( ulong[] x, ref Frame i, ulong value ) => Reg.Set( x, i.M, value );

	[MethodImpl( AggressiveInlining )]
	public static ulong Bits<L>( ulong[] v, ref Frame i ) where L : struct, ILane => v[i.M * 2] & L.Mask;

	[MethodImpl( AggressiveInlining )]
	public static void SetBits( ulong[] v, ref Frame i, ulong value ) => Vector.Set( v, i.M, value, 0 );

	[MethodImpl( AggressiveInlining )]
	public static float Single( ulong[] v, ref Frame i ) => Fp.F32( v[i.M * 2] );

	[MethodImpl( AggressiveInlining )]
	public static void SetSingle( ulong[] v, ref Frame i, float value ) => Vector.Set( v, i.M, Fp.Bits( value ), 0 );
}

public struct RegA : IIndex
{
	[MethodImpl( AggressiveInlining )]
	public static int Of( ref Frame i ) => i.A;

	[MethodImpl( AggressiveInlining )]
	public static ulong Read( ulong[] x, ref Frame i ) => Reg.Get( x, i.A );

	[MethodImpl( AggressiveInlining )]
	public static void Write( ulong[] x, ref Frame i, ulong value ) => Reg.Set( x, i.A, value );

	[MethodImpl( AggressiveInlining )]
	public static ulong Bits<L>( ulong[] v, ref Frame i ) where L : struct, ILane => v[i.A * 2] & L.Mask;

	[MethodImpl( AggressiveInlining )]
	public static void SetBits( ulong[] v, ref Frame i, ulong value ) => Vector.Set( v, i.A, value, 0 );

	[MethodImpl( AggressiveInlining )]
	public static float Single( ulong[] v, ref Frame i ) => Fp.F32( v[i.A * 2] );

	[MethodImpl( AggressiveInlining )]
	public static void SetSingle( ulong[] v, ref Frame i, float value ) => Vector.Set( v, i.A, Fp.Bits( value ), 0 );
}

public struct Imm : INumber { [MethodImpl( AggressiveInlining )] public static ulong Of( ref Frame i ) => i.Imm; }
public struct Imm2 : INumber { [MethodImpl( AggressiveInlining )] public static ulong Of( ref Frame i ) => i.Imm2; }

public interface IConst
{
	static abstract ulong Value { get; }
}

public struct Const1<A> : IConst, INumber where A : struct
{
	public static ulong Value { [MethodImpl( AggressiveInlining )] get => (ulong)(uint)(Unsafe.SizeOf<A>() - 1); }

	[MethodImpl( AggressiveInlining )]
	public static ulong Of( ref Frame i ) => (ulong)(uint)(Unsafe.SizeOf<A>() - 1);
}

public struct Const2<A, B> : IConst, INumber where A : struct where B : struct
{
	public static ulong Value { [MethodImpl( AggressiveInlining )] get => (ulong)(uint)(Unsafe.SizeOf<A>() - 1) << 8 | (ulong)(uint)(Unsafe.SizeOf<B>() - 1); }

	[MethodImpl( AggressiveInlining )]
	public static ulong Of( ref Frame i ) => (ulong)(uint)(Unsafe.SizeOf<A>() - 1) << 8 | (ulong)(uint)(Unsafe.SizeOf<B>() - 1);
}

public struct Const4<A, B, C, D> : IConst, INumber where A : struct where B : struct where C : struct where D : struct
{
	public static ulong Value
	{
		[MethodImpl( AggressiveInlining )]
		get => (ulong)(uint)(Unsafe.SizeOf<A>() - 1) << 24 | (ulong)(uint)(Unsafe.SizeOf<B>() - 1) << 16
			| (ulong)(uint)(Unsafe.SizeOf<C>() - 1) << 8 | (ulong)(uint)(Unsafe.SizeOf<D>() - 1);
	}

	[MethodImpl( AggressiveInlining )]
	public static ulong Of( ref Frame i ) => (ulong)(uint)(Unsafe.SizeOf<A>() - 1) << 24 | (ulong)(uint)(Unsafe.SizeOf<B>() - 1) << 16
		| (ulong)(uint)(Unsafe.SizeOf<C>() - 1) << 8 | (ulong)(uint)(Unsafe.SizeOf<D>() - 1);
}

public struct Const8<A, B, C, D, E, F, G, H> : IConst, INumber
	where A : struct where B : struct where C : struct where D : struct where E : struct where F : struct where G : struct where H : struct
{
	public static ulong Value
	{
		[MethodImpl( AggressiveInlining )]
		get => (ulong)(uint)(Unsafe.SizeOf<A>() - 1) << 56 | (ulong)(uint)(Unsafe.SizeOf<B>() - 1) << 48
			| (ulong)(uint)(Unsafe.SizeOf<C>() - 1) << 40 | (ulong)(uint)(Unsafe.SizeOf<D>() - 1) << 32
			| (ulong)(uint)(Unsafe.SizeOf<E>() - 1) << 24 | (ulong)(uint)(Unsafe.SizeOf<F>() - 1) << 16
			| (ulong)(uint)(Unsafe.SizeOf<G>() - 1) << 8 | (ulong)(uint)(Unsafe.SizeOf<H>() - 1);
	}

	[MethodImpl( AggressiveInlining )]
	public static ulong Of( ref Frame i ) => (ulong)(uint)(Unsafe.SizeOf<A>() - 1) << 56 | (ulong)(uint)(Unsafe.SizeOf<B>() - 1) << 48
		| (ulong)(uint)(Unsafe.SizeOf<C>() - 1) << 40 | (ulong)(uint)(Unsafe.SizeOf<D>() - 1) << 32
		| (ulong)(uint)(Unsafe.SizeOf<E>() - 1) << 24 | (ulong)(uint)(Unsafe.SizeOf<F>() - 1) << 16
		| (ulong)(uint)(Unsafe.SizeOf<G>() - 1) << 8 | (ulong)(uint)(Unsafe.SizeOf<H>() - 1);
}

public struct Register<K> : IIndex where K : struct
{
	[MethodImpl( AggressiveInlining )]
	public static int Of( ref Frame i ) => Unsafe.SizeOf<K>() - 1;

	[MethodImpl( AggressiveInlining )]
	public static ulong Read( ulong[] x, ref Frame i ) => Reg.Get( x, Unsafe.SizeOf<K>() - 1 );

	[MethodImpl( AggressiveInlining )]
	public static void Write( ulong[] x, ref Frame i, ulong value ) => Reg.Set( x, Unsafe.SizeOf<K>() - 1, value );

	[MethodImpl( AggressiveInlining )]
	public static ulong Bits<L>( ulong[] v, ref Frame i ) where L : struct, ILane => v[(Unsafe.SizeOf<K>() - 1) * 2] & L.Mask;

	[MethodImpl( AggressiveInlining )]
	public static void SetBits( ulong[] v, ref Frame i, ulong value ) => Vector.Set( v, Unsafe.SizeOf<K>() - 1, value, 0 );

	[MethodImpl( AggressiveInlining )]
	public static float Single( ulong[] v, ref Frame i ) => Fp.F32( v[(Unsafe.SizeOf<K>() - 1) * 2] );

	[MethodImpl( AggressiveInlining )]
	public static void SetSingle( ulong[] v, ref Frame i, float value ) => Vector.Set( v, Unsafe.SizeOf<K>() - 1, Fp.Bits( value ), 0 );
}

public interface ISize
{
	static abstract bool Is64 { get; }
}

public struct W : ISize { public static bool Is64 { [MethodImpl( AggressiveInlining )] get => false; } }
public struct X : ISize { public static bool Is64 { [MethodImpl( AggressiveInlining )] get => true; } }

public interface ISwitch
{
	static abstract bool On { get; }
}

public struct Yes : ISwitch { public static bool On { [MethodImpl( AggressiveInlining )] get => true; } }
public struct No : ISwitch { public static bool On { [MethodImpl( AggressiveInlining )] get => false; } }
public struct SetFlags : ISwitch { public static bool On { [MethodImpl( AggressiveInlining )] get => true; } }
public struct KeepFlags : ISwitch { public static bool On { [MethodImpl( AggressiveInlining )] get => false; } }

public static class Reg
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Get( ulong[] x, int index ) => index == ArmThread.ZR ? 0 : x[index];

	[MethodImpl( AggressiveInlining )]
	public static void Set( ulong[] x, int index, ulong value )
	{
		if ( index != ArmThread.ZR )
			x[index] = value;
	}

	[MethodImpl( AggressiveInlining )]
	public static ulong Trim<S>( ulong value ) where S : struct, ISize => typeof( S ) == typeof( X ) ? value : (uint)value;
}
