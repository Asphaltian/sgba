using System.Runtime.CompilerServices;
using System.Threading;
using static System.Runtime.CompilerServices.MethodImplOptions;

namespace Emulotl.Switch;

public interface IAddress
{
	static abstract ulong Get( ulong[] x, ref Frame i );
}

public struct AtOffset<N, K> : IAddress where N : struct, IIndex where K : struct, INumber
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Get( ulong[] x, ref Frame i ) => N.Read( x, ref i ) + K.Of( ref i );
}

public struct AtNear<N, C> : IAddress where N : struct, IIndex where C : struct
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Get( ulong[] x, ref Frame i ) => N.Read( x, ref i ) + (ulong)(Unsafe.SizeOf<C>() - 1);
}

public struct BeforeIndex<N, K> : IAddress where N : struct, IIndex where K : struct, INumber
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Get( ulong[] x, ref Frame i )
	{
		ulong address = N.Read( x, ref i ) + K.Of( ref i );
		N.Write( x, ref i, address );
		return address;
	}
}

public struct AfterIndex<N, B> : IAddress where N : struct, IIndex where B : struct, IValue
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Get( ulong[] x, ref Frame i )
	{
		ulong address = N.Read( x, ref i );
		N.Write( x, ref i, address + B.Get( x, ref i ) );
		return address;
	}
}

public struct AtRegister<N, B> : IAddress where N : struct, IIndex where B : struct, IValue
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Get( ulong[] x, ref Frame i ) => N.Read( x, ref i ) + B.Get( x, ref i );
}

public struct AtFixed<K> : IAddress where K : struct, INumber
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Get( ulong[] x, ref Frame i ) => K.Of( ref i );
}

public interface IAccess
{
	static abstract int Bytes { get; }
	static abstract ulong Read( ArmThread t, ulong address );
	static abstract void Write( ArmThread t, ulong address, ulong value );
	static abstract void ReadPair( ArmThread t, ulong address, ulong[] target, int indices );
	static abstract void ReadPair( ArmThread t, ulong address, out ulong first, out ulong second );
	static abstract void WritePair( ArmThread t, ulong address, ulong[] source, int indices );
	static abstract void WritePair( ArmThread t, ulong address, ulong first, ulong second );
}

public static class Pair
{
	[MethodImpl( AggressiveInlining )]
	public static int Of( int first, int second ) => first | second << 8;
}

public struct Access8 : IAccess
{
	public static int Bytes { [MethodImpl( AggressiveInlining )] get => 1; }
	[MethodImpl( AggressiveInlining )] public static ulong Read( ArmThread t, ulong address ) => t.Memory.Read8( address );
	[MethodImpl( AggressiveInlining )] public static void Write( ArmThread t, ulong address, ulong value ) => t.Memory.Write8( address, (byte)value );
	public static void ReadPair( ArmThread t, ulong address, ulong[] target, int indices ) => throw new NotSupportedException();
	public static void ReadPair( ArmThread t, ulong address, out ulong first, out ulong second ) => throw new NotSupportedException();
	public static void WritePair( ArmThread t, ulong address, ulong[] source, int indices ) => throw new NotSupportedException();
	public static void WritePair( ArmThread t, ulong address, ulong first, ulong second ) => throw new NotSupportedException();
}

public struct Access16 : IAccess
{
	public static int Bytes { [MethodImpl( AggressiveInlining )] get => 2; }
	[MethodImpl( AggressiveInlining )] public static ulong Read( ArmThread t, ulong address ) => t.Memory.Read16( address );
	[MethodImpl( AggressiveInlining )] public static void Write( ArmThread t, ulong address, ulong value ) => t.Memory.Write16( address, (ushort)value );
	public static void ReadPair( ArmThread t, ulong address, ulong[] target, int indices ) => throw new NotSupportedException();
	public static void ReadPair( ArmThread t, ulong address, out ulong first, out ulong second ) => throw new NotSupportedException();
	public static void WritePair( ArmThread t, ulong address, ulong[] source, int indices ) => throw new NotSupportedException();
	public static void WritePair( ArmThread t, ulong address, ulong first, ulong second ) => throw new NotSupportedException();
}

public struct Access32 : IAccess
{
	public static int Bytes { [MethodImpl( AggressiveInlining )] get => 4; }
	[MethodImpl( AggressiveInlining )] public static ulong Read( ArmThread t, ulong address ) => t.Memory.Read32( address );
	[MethodImpl( AggressiveInlining )] public static void Write( ArmThread t, ulong address, ulong value ) => t.Memory.Write32( address, (uint)value );
	[MethodImpl( AggressiveInlining )] public static void ReadPair( ArmThread t, ulong address, ulong[] target, int indices ) => t.Memory.ReadPair32( address, target, indices );
	[MethodImpl( AggressiveInlining )]
	public static void ReadPair( ArmThread t, ulong address, out ulong first, out ulong second ) => t.Memory.ReadPair32( address, out first, out second );
	[MethodImpl( AggressiveInlining )] public static void WritePair( ArmThread t, ulong address, ulong[] source, int indices ) => t.Memory.WritePair32( address, source, indices );
	[MethodImpl( AggressiveInlining )] public static void WritePair( ArmThread t, ulong address, ulong first, ulong second ) => t.Memory.WritePair32( address, first, second );
}

public struct Access64 : IAccess
{
	public static int Bytes { [MethodImpl( AggressiveInlining )] get => 8; }
	[MethodImpl( AggressiveInlining )] public static ulong Read( ArmThread t, ulong address ) => t.Memory.Read64( address );
	[MethodImpl( AggressiveInlining )] public static void Write( ArmThread t, ulong address, ulong value ) => t.Memory.Write64( address, value );
	[MethodImpl( AggressiveInlining )] public static void ReadPair( ArmThread t, ulong address, ulong[] target, int indices ) => t.Memory.ReadPair64( address, target, indices );
	[MethodImpl( AggressiveInlining )]
	public static void ReadPair( ArmThread t, ulong address, out ulong first, out ulong second ) => t.Memory.ReadPair64( address, out first, out second );
	[MethodImpl( AggressiveInlining )] public static void WritePair( ArmThread t, ulong address, ulong[] source, int indices ) => t.Memory.WritePair64( address, source, indices );
	[MethodImpl( AggressiveInlining )] public static void WritePair( ArmThread t, ulong address, ulong first, ulong second ) => t.Memory.WritePair64( address, first, second );
}

public struct Far8 : IAccess
{
	public static int Bytes { [MethodImpl( AggressiveInlining )] get => 1; }
	[MethodImpl( NoInlining )] public static ulong Read( ArmThread t, ulong address ) => t.Memory.Read8( address );
	[MethodImpl( NoInlining )] public static void Write( ArmThread t, ulong address, ulong value ) => t.Memory.Write8( address, (byte)value );
	public static void ReadPair( ArmThread t, ulong address, ulong[] target, int indices ) => throw new NotSupportedException();
	public static void ReadPair( ArmThread t, ulong address, out ulong first, out ulong second ) => throw new NotSupportedException();
	public static void WritePair( ArmThread t, ulong address, ulong[] source, int indices ) => throw new NotSupportedException();
	public static void WritePair( ArmThread t, ulong address, ulong first, ulong second ) => throw new NotSupportedException();
}

public struct Far16 : IAccess
{
	public static int Bytes { [MethodImpl( AggressiveInlining )] get => 2; }
	[MethodImpl( NoInlining )] public static ulong Read( ArmThread t, ulong address ) => t.Memory.Read16( address );
	[MethodImpl( NoInlining )] public static void Write( ArmThread t, ulong address, ulong value ) => t.Memory.Write16( address, (ushort)value );
	public static void ReadPair( ArmThread t, ulong address, ulong[] target, int indices ) => throw new NotSupportedException();
	public static void ReadPair( ArmThread t, ulong address, out ulong first, out ulong second ) => throw new NotSupportedException();
	public static void WritePair( ArmThread t, ulong address, ulong[] source, int indices ) => throw new NotSupportedException();
	public static void WritePair( ArmThread t, ulong address, ulong first, ulong second ) => throw new NotSupportedException();
}

public struct Far32 : IAccess
{
	public static int Bytes { [MethodImpl( AggressiveInlining )] get => 4; }
	[MethodImpl( NoInlining )] public static ulong Read( ArmThread t, ulong address ) => t.Memory.Read32( address );
	[MethodImpl( NoInlining )] public static void Write( ArmThread t, ulong address, ulong value ) => t.Memory.Write32( address, (uint)value );
	[MethodImpl( NoInlining )] public static void ReadPair( ArmThread t, ulong address, ulong[] target, int indices ) => t.Memory.ReadPair32( address, target, indices );
	[MethodImpl( AggressiveInlining )]
	public static void ReadPair( ArmThread t, ulong address, out ulong first, out ulong second ) => t.Memory.ReadPair32( address, out first, out second );
	[MethodImpl( NoInlining )] public static void WritePair( ArmThread t, ulong address, ulong[] source, int indices ) => t.Memory.WritePair32( address, source, indices );
	[MethodImpl( NoInlining )] public static void WritePair( ArmThread t, ulong address, ulong first, ulong second ) => t.Memory.WritePair32( address, first, second );
}

public struct Far64 : IAccess
{
	public static int Bytes { [MethodImpl( AggressiveInlining )] get => 8; }
	[MethodImpl( NoInlining )] public static ulong Read( ArmThread t, ulong address ) => t.Memory.Read64( address );
	[MethodImpl( NoInlining )] public static void Write( ArmThread t, ulong address, ulong value ) => t.Memory.Write64( address, value );
	[MethodImpl( NoInlining )] public static void ReadPair( ArmThread t, ulong address, ulong[] target, int indices ) => t.Memory.ReadPair64( address, target, indices );
	[MethodImpl( AggressiveInlining )]
	public static void ReadPair( ArmThread t, ulong address, out ulong first, out ulong second ) => t.Memory.ReadPair64( address, out first, out second );
	[MethodImpl( NoInlining )] public static void WritePair( ArmThread t, ulong address, ulong[] source, int indices ) => t.Memory.WritePair64( address, source, indices );
	[MethodImpl( NoInlining )] public static void WritePair( ArmThread t, ulong address, ulong first, ulong second ) => t.Memory.WritePair64( address, first, second );
}

public struct Load<W, E, S, D, P> : IOp where W : struct, IAccess where E : struct, IExtend where S : struct, ISize where D : struct, IIndex where P : struct, IAddress
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		ulong value = W.Read( t, P.Get( x, ref i ) );
		if ( typeof( E ) != typeof( Uxtx ) )
			value = E.Apply( value );
		D.Write( x, ref i, typeof( S ) == typeof( X ) ? value : (uint)value );
	}
}

public struct LoadAcquire<W, D, P> : IOp where W : struct, IAccess where D : struct, IIndex where P : struct, IAddress
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		ulong value = W.Read( t, P.Get( x, ref i ) );
		t.Acquire();
		D.Write( x, ref i, value );
	}
}

public struct Store<W, D, P> : IOp where W : struct, IAccess where D : struct, IIndex where P : struct, IAddress
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		ulong value = D.Read( x, ref i );
		W.Write( t, P.Get( x, ref i ), value );
	}
}

public struct StoreRelease<W, D, P> : IOp where W : struct, IAccess where D : struct, IIndex where P : struct, IAddress
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		ulong value = D.Read( x, ref i );
		ulong address = P.Get( x, ref i );
		t.Memory.Monitor.Enter( address );
		W.Write( t, address, value );
		t.Memory.Monitor.Leave( address );
	}
}

public struct LoadPair<W, E, D, A, P> : IOp where W : struct, IAccess where E : struct, IExtend where D : struct, IIndex where A : struct, IIndex where P : struct, IAddress
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		W.ReadPair( t, P.Get( x, ref i ), out ulong first, out ulong second );
		if ( typeof( E ) != typeof( Uxtx ) )
		{
			first = E.Apply( first );
			second = E.Apply( second );
		}

		A.Write( x, ref i, second );
		D.Write( x, ref i, first );
	}
}

public struct StorePair<W, D, A, P> : IOp where W : struct, IAccess where D : struct, IIndex where A : struct, IIndex where P : struct, IAddress
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		ulong first = D.Read( x, ref i );
		ulong second = A.Read( x, ref i );
		W.WritePair( t, P.Get( x, ref i ), first, second );
	}
}

public struct LoadVector<W, D, P> : IOp where W : struct, IAccess where D : struct, IIndex where P : struct, IAddress
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i ) => D.SetBits( v, ref i, W.Read( t, P.Get( x, ref i ) ) );
}

public struct StoreVector<W, D, P> : IOp where W : struct, IAccess where D : struct, IIndex where P : struct, IAddress
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i ) => W.Write( t, P.Get( x, ref i ), D.Bits<LaneD>( v, ref i ) );
}

public struct LoadPlaces<W, D, A, P> : IOp where W : struct, IAccess where D : struct where A : struct where P : struct, IAddress
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i ) => W.ReadPair( t, P.Get( x, ref i ), x, (Unsafe.SizeOf<A>() - 1) << 8 | Unsafe.SizeOf<D>() - 1 );
}

public struct StorePlaces<W, D, A, P> : IOp where W : struct, IAccess where D : struct where A : struct where P : struct, IAddress
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i ) => W.WritePair( t, P.Get( x, ref i ), x, (Unsafe.SizeOf<A>() - 1) << 8 | Unsafe.SizeOf<D>() - 1 );
}

public struct LoadSingle<D, P> : IOp where D : struct, IIndex where P : struct, IAddress
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i ) => D.SetSingle( v, ref i, BitConverter.UInt32BitsToSingle( t.Memory.Read32( P.Get( x, ref i ) ) ) );
}

public struct StoreSingle<D, P> : IOp where D : struct, IIndex where P : struct, IAddress
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i ) => t.Memory.Write32( P.Get( x, ref i ), BitConverter.SingleToUInt32Bits( D.Single( v, ref i ) ) );
}

public struct LoadSinglePair<D, A, P> : IOp where D : struct, IIndex where A : struct, IIndex where P : struct, IAddress
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		ulong both = t.Memory.Read64( P.Get( x, ref i ) );
		D.SetSingle( v, ref i, BitConverter.UInt32BitsToSingle( (uint)both ) );
		A.SetSingle( v, ref i, BitConverter.UInt32BitsToSingle( (uint)(both >> 32) ) );
	}
}

public struct StoreSinglePair<D, A, P> : IOp where D : struct, IIndex where A : struct, IIndex where P : struct, IAddress
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		ulong address = P.Get( x, ref i );
		t.Memory.Write64( address, BitConverter.SingleToUInt32Bits( D.Single( v, ref i ) ) | (ulong)BitConverter.SingleToUInt32Bits( A.Single( v, ref i ) ) << 32 );
	}
}

public struct LoadQuad<W, D, P> : IOp where W : struct, IAccess where D : struct, IIndex where P : struct, IAddress
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		ulong address = P.Get( x, ref i );
		int d = D.Of( ref i ) * 2;
		W.ReadPair( t, address, v, Pair.Of( d, d + 1 ) );
	}
}

public struct StoreQuad<W, D, P> : IOp where W : struct, IAccess where D : struct, IIndex where P : struct, IAddress
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		ulong address = P.Get( x, ref i );
		int d = D.Of( ref i ) * 2;
		W.WritePair( t, address, v, Pair.Of( d, d + 1 ) );
	}
}

public struct LoadVectorPair<W, D, A, P> : IOp where W : struct, IAccess where D : struct, IIndex where A : struct, IIndex where P : struct, IAddress
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		ulong address = P.Get( x, ref i );
		int d = D.Of( ref i ) * 2;
		int a = A.Of( ref i ) * 2;
		W.ReadPair( t, address, v, Pair.Of( d, a ) );
		v[a + 1] = 0;
		v[d + 1] = 0;
	}
}

public struct StoreVectorPair<W, D, A, P> : IOp where W : struct, IAccess where D : struct, IIndex where A : struct, IIndex where P : struct, IAddress
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		ulong address = P.Get( x, ref i );
		W.WritePair( t, address, v, Pair.Of( D.Of( ref i ) * 2, A.Of( ref i ) * 2 ) );
	}
}

public struct LoadQuadPair<W, D, A, P> : IOp where W : struct, IAccess where D : struct, IIndex where A : struct, IIndex where P : struct, IAddress
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		ulong address = P.Get( x, ref i );
		int d = D.Of( ref i ) * 2;
		int a = A.Of( ref i ) * 2;
		W.ReadPair( t, address, v, Pair.Of( d, d + 1 ) );
		W.ReadPair( t, address + 16, v, Pair.Of( a, a + 1 ) );
	}
}

public struct StoreQuadPair<W, D, A, P> : IOp where W : struct, IAccess where D : struct, IIndex where A : struct, IIndex where P : struct, IAddress
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		ulong address = P.Get( x, ref i );
		int d = D.Of( ref i ) * 2;
		int a = A.Of( ref i ) * 2;
		W.WritePair( t, address, v, Pair.Of( d, d + 1 ) );
		W.WritePair( t, address + 16, v, Pair.Of( a, a + 1 ) );
	}
}

public struct LoadExclusive<W, D, N> : IShared where W : struct, IAccess where D : struct, IIndex where N : struct, IIndex
{
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		ulong address = N.Read( x, ref i );
		t.ExclusiveVersion = t.Memory.Monitor.Read( address );
		ulong value = W.Read( t, address );
		t.ExclusiveAddress = address;
		t.ExclusiveLow = value;
		D.Write( x, ref i, value );
	}
}

public struct LoadExclusivePair<W, D, A, N> : IShared where W : struct, IAccess where D : struct, IIndex where A : struct, IIndex where N : struct, IIndex
{
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		ulong address = N.Read( x, ref i );
		t.ExclusiveVersion = t.Memory.Monitor.Read( address );
		ulong low = W.Read( t, address );
		ulong high = W.Read( t, address + (ulong)W.Bytes );
		t.ExclusiveAddress = address;
		t.ExclusiveLow = low;
		t.ExclusiveHigh = high;
		D.Write( x, ref i, low );
		A.Write( x, ref i, high );
	}
}

public struct StoreExclusive<W, D, N, M> : IShared where W : struct, IAccess where D : struct, IIndex where N : struct, IIndex where M : struct, IIndex
{
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		ulong address = N.Read( x, ref i );
		bool owned = t.ExclusiveAddress == address && t.Memory.Monitor.TryEnter( address, t.ExclusiveVersion );
		if ( owned )
		{
			owned = W.Read( t, address ) == t.ExclusiveLow;
			if ( owned )
				W.Write( t, address, D.Read( x, ref i ) );
			t.Memory.Monitor.Leave( address );
		}

		t.ExclusiveAddress = ulong.MaxValue;
		M.Write( x, ref i, owned ? 0UL : 1UL );
	}
}

public struct StoreExclusivePair<W, D, A, N, M> : IShared
	where W : struct, IAccess where D : struct, IIndex where A : struct, IIndex where N : struct, IIndex where M : struct, IIndex
{
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i )
	{
		ulong address = N.Read( x, ref i );
		ulong next = address + (ulong)W.Bytes;
		bool owned = t.ExclusiveAddress == address && t.Memory.Monitor.TryEnter( address, t.ExclusiveVersion );
		if ( owned )
		{
			owned = W.Read( t, address ) == t.ExclusiveLow && W.Read( t, next ) == t.ExclusiveHigh;
			if ( owned )
			{
				W.Write( t, address, D.Read( x, ref i ) );
				W.Write( t, next, A.Read( x, ref i ) );
			}

			t.Memory.Monitor.Leave( address );
		}

		t.ExclusiveAddress = ulong.MaxValue;
		M.Write( x, ref i, owned ? 0UL : 1UL );
	}
}

public struct ClearExclusive : IOp
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i ) => t.ExclusiveAddress = ulong.MaxValue;
}

public struct MemoryBarrier : IOp
{
	[MethodImpl( AggressiveInlining )]
	public static void Run( ArmThread t, ulong[] x, ulong[] v, ref Frame i ) => Interlocked.MemoryBarrier();
}
