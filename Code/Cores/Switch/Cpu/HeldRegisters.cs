using System.Runtime.CompilerServices;
using static System.Runtime.CompilerServices.MethodImplOptions;

namespace Emulotl.Switch;

public struct Frame
{
	public ulong X0, X1, X2, X3, X4, X5, X6, X7, X8, X9, X10, X11, X12, X13, X14, X15;
	public ulong X16, X17, X18, X19, X20, X21, X22, X23, X24, X25, X26, X27, X28, X29, X30, X31;
	public float S0, S1, S2, S3, S4, S5, S6, S7, S8, S9, S10, S11, S12, S13, S14, S15;
	public float S16, S17, S18, S19, S20, S21, S22, S23, S24, S25, S26, S27, S28, S29, S30, S31;
	public ulong Imm;
	public ulong Imm2;
	public byte D;
	public byte N;
	public byte M;
	public byte A;
}

public struct Known { }
public struct Fetched { }
public struct Written { }
public struct Held { }

public struct HolderX0<S> : IIndex where S : struct
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Read( ulong[] x, ref Frame i ) => typeof( S ) == typeof( Written ) ? x[0] : typeof( S ) == typeof( Fetched ) ? i.X0 = x[0] : i.X0;

	[MethodImpl( AggressiveInlining )]
	public static void Write( ulong[] x, ref Frame i, ulong value ) => i.X0 = typeof( S ) == typeof( Held ) ? value : x[0] = value;
}

public struct HolderX1<S> : IIndex where S : struct
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Read( ulong[] x, ref Frame i ) => typeof( S ) == typeof( Written ) ? x[1] : typeof( S ) == typeof( Fetched ) ? i.X1 = x[1] : i.X1;

	[MethodImpl( AggressiveInlining )]
	public static void Write( ulong[] x, ref Frame i, ulong value ) => i.X1 = typeof( S ) == typeof( Held ) ? value : x[1] = value;
}

public struct HolderX2<S> : IIndex where S : struct
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Read( ulong[] x, ref Frame i ) => typeof( S ) == typeof( Written ) ? x[2] : typeof( S ) == typeof( Fetched ) ? i.X2 = x[2] : i.X2;

	[MethodImpl( AggressiveInlining )]
	public static void Write( ulong[] x, ref Frame i, ulong value ) => i.X2 = typeof( S ) == typeof( Held ) ? value : x[2] = value;
}

public struct HolderX3<S> : IIndex where S : struct
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Read( ulong[] x, ref Frame i ) => typeof( S ) == typeof( Written ) ? x[3] : typeof( S ) == typeof( Fetched ) ? i.X3 = x[3] : i.X3;

	[MethodImpl( AggressiveInlining )]
	public static void Write( ulong[] x, ref Frame i, ulong value ) => i.X3 = typeof( S ) == typeof( Held ) ? value : x[3] = value;
}

public struct HolderX4<S> : IIndex where S : struct
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Read( ulong[] x, ref Frame i ) => typeof( S ) == typeof( Written ) ? x[4] : typeof( S ) == typeof( Fetched ) ? i.X4 = x[4] : i.X4;

	[MethodImpl( AggressiveInlining )]
	public static void Write( ulong[] x, ref Frame i, ulong value ) => i.X4 = typeof( S ) == typeof( Held ) ? value : x[4] = value;
}

public struct HolderX5<S> : IIndex where S : struct
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Read( ulong[] x, ref Frame i ) => typeof( S ) == typeof( Written ) ? x[5] : typeof( S ) == typeof( Fetched ) ? i.X5 = x[5] : i.X5;

	[MethodImpl( AggressiveInlining )]
	public static void Write( ulong[] x, ref Frame i, ulong value ) => i.X5 = typeof( S ) == typeof( Held ) ? value : x[5] = value;
}

public struct HolderX6<S> : IIndex where S : struct
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Read( ulong[] x, ref Frame i ) => typeof( S ) == typeof( Written ) ? x[6] : typeof( S ) == typeof( Fetched ) ? i.X6 = x[6] : i.X6;

	[MethodImpl( AggressiveInlining )]
	public static void Write( ulong[] x, ref Frame i, ulong value ) => i.X6 = typeof( S ) == typeof( Held ) ? value : x[6] = value;
}

public struct HolderX7<S> : IIndex where S : struct
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Read( ulong[] x, ref Frame i ) => typeof( S ) == typeof( Written ) ? x[7] : typeof( S ) == typeof( Fetched ) ? i.X7 = x[7] : i.X7;

	[MethodImpl( AggressiveInlining )]
	public static void Write( ulong[] x, ref Frame i, ulong value ) => i.X7 = typeof( S ) == typeof( Held ) ? value : x[7] = value;
}

public struct HolderX8<S> : IIndex where S : struct
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Read( ulong[] x, ref Frame i ) => typeof( S ) == typeof( Written ) ? x[8] : typeof( S ) == typeof( Fetched ) ? i.X8 = x[8] : i.X8;

	[MethodImpl( AggressiveInlining )]
	public static void Write( ulong[] x, ref Frame i, ulong value ) => i.X8 = typeof( S ) == typeof( Held ) ? value : x[8] = value;
}

public struct HolderX9<S> : IIndex where S : struct
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Read( ulong[] x, ref Frame i ) => typeof( S ) == typeof( Written ) ? x[9] : typeof( S ) == typeof( Fetched ) ? i.X9 = x[9] : i.X9;

	[MethodImpl( AggressiveInlining )]
	public static void Write( ulong[] x, ref Frame i, ulong value ) => i.X9 = typeof( S ) == typeof( Held ) ? value : x[9] = value;
}

public struct HolderX10<S> : IIndex where S : struct
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Read( ulong[] x, ref Frame i ) => typeof( S ) == typeof( Written ) ? x[10] : typeof( S ) == typeof( Fetched ) ? i.X10 = x[10] : i.X10;

	[MethodImpl( AggressiveInlining )]
	public static void Write( ulong[] x, ref Frame i, ulong value ) => i.X10 = typeof( S ) == typeof( Held ) ? value : x[10] = value;
}

public struct HolderX11<S> : IIndex where S : struct
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Read( ulong[] x, ref Frame i ) => typeof( S ) == typeof( Written ) ? x[11] : typeof( S ) == typeof( Fetched ) ? i.X11 = x[11] : i.X11;

	[MethodImpl( AggressiveInlining )]
	public static void Write( ulong[] x, ref Frame i, ulong value ) => i.X11 = typeof( S ) == typeof( Held ) ? value : x[11] = value;
}

public struct HolderX12<S> : IIndex where S : struct
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Read( ulong[] x, ref Frame i ) => typeof( S ) == typeof( Written ) ? x[12] : typeof( S ) == typeof( Fetched ) ? i.X12 = x[12] : i.X12;

	[MethodImpl( AggressiveInlining )]
	public static void Write( ulong[] x, ref Frame i, ulong value ) => i.X12 = typeof( S ) == typeof( Held ) ? value : x[12] = value;
}

public struct HolderX13<S> : IIndex where S : struct
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Read( ulong[] x, ref Frame i ) => typeof( S ) == typeof( Written ) ? x[13] : typeof( S ) == typeof( Fetched ) ? i.X13 = x[13] : i.X13;

	[MethodImpl( AggressiveInlining )]
	public static void Write( ulong[] x, ref Frame i, ulong value ) => i.X13 = typeof( S ) == typeof( Held ) ? value : x[13] = value;
}

public struct HolderX14<S> : IIndex where S : struct
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Read( ulong[] x, ref Frame i ) => typeof( S ) == typeof( Written ) ? x[14] : typeof( S ) == typeof( Fetched ) ? i.X14 = x[14] : i.X14;

	[MethodImpl( AggressiveInlining )]
	public static void Write( ulong[] x, ref Frame i, ulong value ) => i.X14 = typeof( S ) == typeof( Held ) ? value : x[14] = value;
}

public struct HolderX15<S> : IIndex where S : struct
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Read( ulong[] x, ref Frame i ) => typeof( S ) == typeof( Written ) ? x[15] : typeof( S ) == typeof( Fetched ) ? i.X15 = x[15] : i.X15;

	[MethodImpl( AggressiveInlining )]
	public static void Write( ulong[] x, ref Frame i, ulong value ) => i.X15 = typeof( S ) == typeof( Held ) ? value : x[15] = value;
}

public struct HolderX16<S> : IIndex where S : struct
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Read( ulong[] x, ref Frame i ) => typeof( S ) == typeof( Written ) ? x[16] : typeof( S ) == typeof( Fetched ) ? i.X16 = x[16] : i.X16;

	[MethodImpl( AggressiveInlining )]
	public static void Write( ulong[] x, ref Frame i, ulong value ) => i.X16 = typeof( S ) == typeof( Held ) ? value : x[16] = value;
}

public struct HolderX17<S> : IIndex where S : struct
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Read( ulong[] x, ref Frame i ) => typeof( S ) == typeof( Written ) ? x[17] : typeof( S ) == typeof( Fetched ) ? i.X17 = x[17] : i.X17;

	[MethodImpl( AggressiveInlining )]
	public static void Write( ulong[] x, ref Frame i, ulong value ) => i.X17 = typeof( S ) == typeof( Held ) ? value : x[17] = value;
}

public struct HolderX18<S> : IIndex where S : struct
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Read( ulong[] x, ref Frame i ) => typeof( S ) == typeof( Written ) ? x[18] : typeof( S ) == typeof( Fetched ) ? i.X18 = x[18] : i.X18;

	[MethodImpl( AggressiveInlining )]
	public static void Write( ulong[] x, ref Frame i, ulong value ) => i.X18 = typeof( S ) == typeof( Held ) ? value : x[18] = value;
}

public struct HolderX19<S> : IIndex where S : struct
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Read( ulong[] x, ref Frame i ) => typeof( S ) == typeof( Written ) ? x[19] : typeof( S ) == typeof( Fetched ) ? i.X19 = x[19] : i.X19;

	[MethodImpl( AggressiveInlining )]
	public static void Write( ulong[] x, ref Frame i, ulong value ) => i.X19 = typeof( S ) == typeof( Held ) ? value : x[19] = value;
}

public struct HolderX20<S> : IIndex where S : struct
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Read( ulong[] x, ref Frame i ) => typeof( S ) == typeof( Written ) ? x[20] : typeof( S ) == typeof( Fetched ) ? i.X20 = x[20] : i.X20;

	[MethodImpl( AggressiveInlining )]
	public static void Write( ulong[] x, ref Frame i, ulong value ) => i.X20 = typeof( S ) == typeof( Held ) ? value : x[20] = value;
}

public struct HolderX21<S> : IIndex where S : struct
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Read( ulong[] x, ref Frame i ) => typeof( S ) == typeof( Written ) ? x[21] : typeof( S ) == typeof( Fetched ) ? i.X21 = x[21] : i.X21;

	[MethodImpl( AggressiveInlining )]
	public static void Write( ulong[] x, ref Frame i, ulong value ) => i.X21 = typeof( S ) == typeof( Held ) ? value : x[21] = value;
}

public struct HolderX22<S> : IIndex where S : struct
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Read( ulong[] x, ref Frame i ) => typeof( S ) == typeof( Written ) ? x[22] : typeof( S ) == typeof( Fetched ) ? i.X22 = x[22] : i.X22;

	[MethodImpl( AggressiveInlining )]
	public static void Write( ulong[] x, ref Frame i, ulong value ) => i.X22 = typeof( S ) == typeof( Held ) ? value : x[22] = value;
}

public struct HolderX23<S> : IIndex where S : struct
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Read( ulong[] x, ref Frame i ) => typeof( S ) == typeof( Written ) ? x[23] : typeof( S ) == typeof( Fetched ) ? i.X23 = x[23] : i.X23;

	[MethodImpl( AggressiveInlining )]
	public static void Write( ulong[] x, ref Frame i, ulong value ) => i.X23 = typeof( S ) == typeof( Held ) ? value : x[23] = value;
}

public struct HolderX24<S> : IIndex where S : struct
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Read( ulong[] x, ref Frame i ) => typeof( S ) == typeof( Written ) ? x[24] : typeof( S ) == typeof( Fetched ) ? i.X24 = x[24] : i.X24;

	[MethodImpl( AggressiveInlining )]
	public static void Write( ulong[] x, ref Frame i, ulong value ) => i.X24 = typeof( S ) == typeof( Held ) ? value : x[24] = value;
}

public struct HolderX25<S> : IIndex where S : struct
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Read( ulong[] x, ref Frame i ) => typeof( S ) == typeof( Written ) ? x[25] : typeof( S ) == typeof( Fetched ) ? i.X25 = x[25] : i.X25;

	[MethodImpl( AggressiveInlining )]
	public static void Write( ulong[] x, ref Frame i, ulong value ) => i.X25 = typeof( S ) == typeof( Held ) ? value : x[25] = value;
}

public struct HolderX26<S> : IIndex where S : struct
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Read( ulong[] x, ref Frame i ) => typeof( S ) == typeof( Written ) ? x[26] : typeof( S ) == typeof( Fetched ) ? i.X26 = x[26] : i.X26;

	[MethodImpl( AggressiveInlining )]
	public static void Write( ulong[] x, ref Frame i, ulong value ) => i.X26 = typeof( S ) == typeof( Held ) ? value : x[26] = value;
}

public struct HolderX27<S> : IIndex where S : struct
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Read( ulong[] x, ref Frame i ) => typeof( S ) == typeof( Written ) ? x[27] : typeof( S ) == typeof( Fetched ) ? i.X27 = x[27] : i.X27;

	[MethodImpl( AggressiveInlining )]
	public static void Write( ulong[] x, ref Frame i, ulong value ) => i.X27 = typeof( S ) == typeof( Held ) ? value : x[27] = value;
}

public struct HolderX28<S> : IIndex where S : struct
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Read( ulong[] x, ref Frame i ) => typeof( S ) == typeof( Written ) ? x[28] : typeof( S ) == typeof( Fetched ) ? i.X28 = x[28] : i.X28;

	[MethodImpl( AggressiveInlining )]
	public static void Write( ulong[] x, ref Frame i, ulong value ) => i.X28 = typeof( S ) == typeof( Held ) ? value : x[28] = value;
}

public struct HolderX29<S> : IIndex where S : struct
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Read( ulong[] x, ref Frame i ) => typeof( S ) == typeof( Written ) ? x[29] : typeof( S ) == typeof( Fetched ) ? i.X29 = x[29] : i.X29;

	[MethodImpl( AggressiveInlining )]
	public static void Write( ulong[] x, ref Frame i, ulong value ) => i.X29 = typeof( S ) == typeof( Held ) ? value : x[29] = value;
}

public struct HolderX30<S> : IIndex where S : struct
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Read( ulong[] x, ref Frame i ) => typeof( S ) == typeof( Written ) ? x[30] : typeof( S ) == typeof( Fetched ) ? i.X30 = x[30] : i.X30;

	[MethodImpl( AggressiveInlining )]
	public static void Write( ulong[] x, ref Frame i, ulong value ) => i.X30 = typeof( S ) == typeof( Held ) ? value : x[30] = value;
}

public struct HolderX31<S> : IIndex where S : struct
{
	[MethodImpl( AggressiveInlining )]
	public static ulong Read( ulong[] x, ref Frame i ) => typeof( S ) == typeof( Written ) ? x[31] : typeof( S ) == typeof( Fetched ) ? i.X31 = x[31] : i.X31;

	[MethodImpl( AggressiveInlining )]
	public static void Write( ulong[] x, ref Frame i, ulong value ) => i.X31 = typeof( S ) == typeof( Held ) ? value : x[31] = value;
}

public struct HolderS0<S> : IIndex where S : struct
{
	public static bool IsHeld { [MethodImpl( AggressiveInlining )] get => true; }

	[MethodImpl( AggressiveInlining )]
	public static ulong Bits<L>( ulong[] v, ref Frame i ) where L : struct, ILane => Fp.Bits( Single( v, ref i ) );

	[MethodImpl( AggressiveInlining )]
	public static void SetBits( ulong[] v, ref Frame i, ulong value ) => SetSingle( v, ref i, Fp.F32( value ) );

	[MethodImpl( AggressiveInlining )]
	public static float Single( ulong[] v, ref Frame i ) => typeof( S ) == typeof( Written ) ? Fp.F32( v[0] ) : typeof( S ) == typeof( Fetched ) ? i.S0 = Fp.F32( v[0] ) : i.S0;

	[MethodImpl( AggressiveInlining )]
	public static void SetSingle( ulong[] v, ref Frame i, float value )
	{
		i.S0 = value;
		if ( typeof( S ) != typeof( Held ) )
			Vector.Set( v, 0, Fp.Bits( value ), 0 );
	}
}

public struct HolderS1<S> : IIndex where S : struct
{
	public static bool IsHeld { [MethodImpl( AggressiveInlining )] get => true; }

	[MethodImpl( AggressiveInlining )]
	public static ulong Bits<L>( ulong[] v, ref Frame i ) where L : struct, ILane => Fp.Bits( Single( v, ref i ) );

	[MethodImpl( AggressiveInlining )]
	public static void SetBits( ulong[] v, ref Frame i, ulong value ) => SetSingle( v, ref i, Fp.F32( value ) );

	[MethodImpl( AggressiveInlining )]
	public static float Single( ulong[] v, ref Frame i ) => typeof( S ) == typeof( Written ) ? Fp.F32( v[2] ) : typeof( S ) == typeof( Fetched ) ? i.S1 = Fp.F32( v[2] ) : i.S1;

	[MethodImpl( AggressiveInlining )]
	public static void SetSingle( ulong[] v, ref Frame i, float value )
	{
		i.S1 = value;
		if ( typeof( S ) != typeof( Held ) )
			Vector.Set( v, 1, Fp.Bits( value ), 0 );
	}
}

public struct HolderS2<S> : IIndex where S : struct
{
	public static bool IsHeld { [MethodImpl( AggressiveInlining )] get => true; }

	[MethodImpl( AggressiveInlining )]
	public static ulong Bits<L>( ulong[] v, ref Frame i ) where L : struct, ILane => Fp.Bits( Single( v, ref i ) );

	[MethodImpl( AggressiveInlining )]
	public static void SetBits( ulong[] v, ref Frame i, ulong value ) => SetSingle( v, ref i, Fp.F32( value ) );

	[MethodImpl( AggressiveInlining )]
	public static float Single( ulong[] v, ref Frame i ) => typeof( S ) == typeof( Written ) ? Fp.F32( v[4] ) : typeof( S ) == typeof( Fetched ) ? i.S2 = Fp.F32( v[4] ) : i.S2;

	[MethodImpl( AggressiveInlining )]
	public static void SetSingle( ulong[] v, ref Frame i, float value )
	{
		i.S2 = value;
		if ( typeof( S ) != typeof( Held ) )
			Vector.Set( v, 2, Fp.Bits( value ), 0 );
	}
}

public struct HolderS3<S> : IIndex where S : struct
{
	public static bool IsHeld { [MethodImpl( AggressiveInlining )] get => true; }

	[MethodImpl( AggressiveInlining )]
	public static ulong Bits<L>( ulong[] v, ref Frame i ) where L : struct, ILane => Fp.Bits( Single( v, ref i ) );

	[MethodImpl( AggressiveInlining )]
	public static void SetBits( ulong[] v, ref Frame i, ulong value ) => SetSingle( v, ref i, Fp.F32( value ) );

	[MethodImpl( AggressiveInlining )]
	public static float Single( ulong[] v, ref Frame i ) => typeof( S ) == typeof( Written ) ? Fp.F32( v[6] ) : typeof( S ) == typeof( Fetched ) ? i.S3 = Fp.F32( v[6] ) : i.S3;

	[MethodImpl( AggressiveInlining )]
	public static void SetSingle( ulong[] v, ref Frame i, float value )
	{
		i.S3 = value;
		if ( typeof( S ) != typeof( Held ) )
			Vector.Set( v, 3, Fp.Bits( value ), 0 );
	}
}

public struct HolderS4<S> : IIndex where S : struct
{
	public static bool IsHeld { [MethodImpl( AggressiveInlining )] get => true; }

	[MethodImpl( AggressiveInlining )]
	public static ulong Bits<L>( ulong[] v, ref Frame i ) where L : struct, ILane => Fp.Bits( Single( v, ref i ) );

	[MethodImpl( AggressiveInlining )]
	public static void SetBits( ulong[] v, ref Frame i, ulong value ) => SetSingle( v, ref i, Fp.F32( value ) );

	[MethodImpl( AggressiveInlining )]
	public static float Single( ulong[] v, ref Frame i ) => typeof( S ) == typeof( Written ) ? Fp.F32( v[8] ) : typeof( S ) == typeof( Fetched ) ? i.S4 = Fp.F32( v[8] ) : i.S4;

	[MethodImpl( AggressiveInlining )]
	public static void SetSingle( ulong[] v, ref Frame i, float value )
	{
		i.S4 = value;
		if ( typeof( S ) != typeof( Held ) )
			Vector.Set( v, 4, Fp.Bits( value ), 0 );
	}
}

public struct HolderS5<S> : IIndex where S : struct
{
	public static bool IsHeld { [MethodImpl( AggressiveInlining )] get => true; }

	[MethodImpl( AggressiveInlining )]
	public static ulong Bits<L>( ulong[] v, ref Frame i ) where L : struct, ILane => Fp.Bits( Single( v, ref i ) );

	[MethodImpl( AggressiveInlining )]
	public static void SetBits( ulong[] v, ref Frame i, ulong value ) => SetSingle( v, ref i, Fp.F32( value ) );

	[MethodImpl( AggressiveInlining )]
	public static float Single( ulong[] v, ref Frame i ) => typeof( S ) == typeof( Written ) ? Fp.F32( v[10] ) : typeof( S ) == typeof( Fetched ) ? i.S5 = Fp.F32( v[10] ) : i.S5;

	[MethodImpl( AggressiveInlining )]
	public static void SetSingle( ulong[] v, ref Frame i, float value )
	{
		i.S5 = value;
		if ( typeof( S ) != typeof( Held ) )
			Vector.Set( v, 5, Fp.Bits( value ), 0 );
	}
}

public struct HolderS6<S> : IIndex where S : struct
{
	public static bool IsHeld { [MethodImpl( AggressiveInlining )] get => true; }

	[MethodImpl( AggressiveInlining )]
	public static ulong Bits<L>( ulong[] v, ref Frame i ) where L : struct, ILane => Fp.Bits( Single( v, ref i ) );

	[MethodImpl( AggressiveInlining )]
	public static void SetBits( ulong[] v, ref Frame i, ulong value ) => SetSingle( v, ref i, Fp.F32( value ) );

	[MethodImpl( AggressiveInlining )]
	public static float Single( ulong[] v, ref Frame i ) => typeof( S ) == typeof( Written ) ? Fp.F32( v[12] ) : typeof( S ) == typeof( Fetched ) ? i.S6 = Fp.F32( v[12] ) : i.S6;

	[MethodImpl( AggressiveInlining )]
	public static void SetSingle( ulong[] v, ref Frame i, float value )
	{
		i.S6 = value;
		if ( typeof( S ) != typeof( Held ) )
			Vector.Set( v, 6, Fp.Bits( value ), 0 );
	}
}

public struct HolderS7<S> : IIndex where S : struct
{
	public static bool IsHeld { [MethodImpl( AggressiveInlining )] get => true; }

	[MethodImpl( AggressiveInlining )]
	public static ulong Bits<L>( ulong[] v, ref Frame i ) where L : struct, ILane => Fp.Bits( Single( v, ref i ) );

	[MethodImpl( AggressiveInlining )]
	public static void SetBits( ulong[] v, ref Frame i, ulong value ) => SetSingle( v, ref i, Fp.F32( value ) );

	[MethodImpl( AggressiveInlining )]
	public static float Single( ulong[] v, ref Frame i ) => typeof( S ) == typeof( Written ) ? Fp.F32( v[14] ) : typeof( S ) == typeof( Fetched ) ? i.S7 = Fp.F32( v[14] ) : i.S7;

	[MethodImpl( AggressiveInlining )]
	public static void SetSingle( ulong[] v, ref Frame i, float value )
	{
		i.S7 = value;
		if ( typeof( S ) != typeof( Held ) )
			Vector.Set( v, 7, Fp.Bits( value ), 0 );
	}
}

public struct HolderS8<S> : IIndex where S : struct
{
	public static bool IsHeld { [MethodImpl( AggressiveInlining )] get => true; }

	[MethodImpl( AggressiveInlining )]
	public static ulong Bits<L>( ulong[] v, ref Frame i ) where L : struct, ILane => Fp.Bits( Single( v, ref i ) );

	[MethodImpl( AggressiveInlining )]
	public static void SetBits( ulong[] v, ref Frame i, ulong value ) => SetSingle( v, ref i, Fp.F32( value ) );

	[MethodImpl( AggressiveInlining )]
	public static float Single( ulong[] v, ref Frame i ) => typeof( S ) == typeof( Written ) ? Fp.F32( v[16] ) : typeof( S ) == typeof( Fetched ) ? i.S8 = Fp.F32( v[16] ) : i.S8;

	[MethodImpl( AggressiveInlining )]
	public static void SetSingle( ulong[] v, ref Frame i, float value )
	{
		i.S8 = value;
		if ( typeof( S ) != typeof( Held ) )
			Vector.Set( v, 8, Fp.Bits( value ), 0 );
	}
}

public struct HolderS9<S> : IIndex where S : struct
{
	public static bool IsHeld { [MethodImpl( AggressiveInlining )] get => true; }

	[MethodImpl( AggressiveInlining )]
	public static ulong Bits<L>( ulong[] v, ref Frame i ) where L : struct, ILane => Fp.Bits( Single( v, ref i ) );

	[MethodImpl( AggressiveInlining )]
	public static void SetBits( ulong[] v, ref Frame i, ulong value ) => SetSingle( v, ref i, Fp.F32( value ) );

	[MethodImpl( AggressiveInlining )]
	public static float Single( ulong[] v, ref Frame i ) => typeof( S ) == typeof( Written ) ? Fp.F32( v[18] ) : typeof( S ) == typeof( Fetched ) ? i.S9 = Fp.F32( v[18] ) : i.S9;

	[MethodImpl( AggressiveInlining )]
	public static void SetSingle( ulong[] v, ref Frame i, float value )
	{
		i.S9 = value;
		if ( typeof( S ) != typeof( Held ) )
			Vector.Set( v, 9, Fp.Bits( value ), 0 );
	}
}

public struct HolderS10<S> : IIndex where S : struct
{
	public static bool IsHeld { [MethodImpl( AggressiveInlining )] get => true; }

	[MethodImpl( AggressiveInlining )]
	public static ulong Bits<L>( ulong[] v, ref Frame i ) where L : struct, ILane => Fp.Bits( Single( v, ref i ) );

	[MethodImpl( AggressiveInlining )]
	public static void SetBits( ulong[] v, ref Frame i, ulong value ) => SetSingle( v, ref i, Fp.F32( value ) );

	[MethodImpl( AggressiveInlining )]
	public static float Single( ulong[] v, ref Frame i ) => typeof( S ) == typeof( Written ) ? Fp.F32( v[20] ) : typeof( S ) == typeof( Fetched ) ? i.S10 = Fp.F32( v[20] ) : i.S10;

	[MethodImpl( AggressiveInlining )]
	public static void SetSingle( ulong[] v, ref Frame i, float value )
	{
		i.S10 = value;
		if ( typeof( S ) != typeof( Held ) )
			Vector.Set( v, 10, Fp.Bits( value ), 0 );
	}
}

public struct HolderS11<S> : IIndex where S : struct
{
	public static bool IsHeld { [MethodImpl( AggressiveInlining )] get => true; }

	[MethodImpl( AggressiveInlining )]
	public static ulong Bits<L>( ulong[] v, ref Frame i ) where L : struct, ILane => Fp.Bits( Single( v, ref i ) );

	[MethodImpl( AggressiveInlining )]
	public static void SetBits( ulong[] v, ref Frame i, ulong value ) => SetSingle( v, ref i, Fp.F32( value ) );

	[MethodImpl( AggressiveInlining )]
	public static float Single( ulong[] v, ref Frame i ) => typeof( S ) == typeof( Written ) ? Fp.F32( v[22] ) : typeof( S ) == typeof( Fetched ) ? i.S11 = Fp.F32( v[22] ) : i.S11;

	[MethodImpl( AggressiveInlining )]
	public static void SetSingle( ulong[] v, ref Frame i, float value )
	{
		i.S11 = value;
		if ( typeof( S ) != typeof( Held ) )
			Vector.Set( v, 11, Fp.Bits( value ), 0 );
	}
}

public struct HolderS12<S> : IIndex where S : struct
{
	public static bool IsHeld { [MethodImpl( AggressiveInlining )] get => true; }

	[MethodImpl( AggressiveInlining )]
	public static ulong Bits<L>( ulong[] v, ref Frame i ) where L : struct, ILane => Fp.Bits( Single( v, ref i ) );

	[MethodImpl( AggressiveInlining )]
	public static void SetBits( ulong[] v, ref Frame i, ulong value ) => SetSingle( v, ref i, Fp.F32( value ) );

	[MethodImpl( AggressiveInlining )]
	public static float Single( ulong[] v, ref Frame i ) => typeof( S ) == typeof( Written ) ? Fp.F32( v[24] ) : typeof( S ) == typeof( Fetched ) ? i.S12 = Fp.F32( v[24] ) : i.S12;

	[MethodImpl( AggressiveInlining )]
	public static void SetSingle( ulong[] v, ref Frame i, float value )
	{
		i.S12 = value;
		if ( typeof( S ) != typeof( Held ) )
			Vector.Set( v, 12, Fp.Bits( value ), 0 );
	}
}

public struct HolderS13<S> : IIndex where S : struct
{
	public static bool IsHeld { [MethodImpl( AggressiveInlining )] get => true; }

	[MethodImpl( AggressiveInlining )]
	public static ulong Bits<L>( ulong[] v, ref Frame i ) where L : struct, ILane => Fp.Bits( Single( v, ref i ) );

	[MethodImpl( AggressiveInlining )]
	public static void SetBits( ulong[] v, ref Frame i, ulong value ) => SetSingle( v, ref i, Fp.F32( value ) );

	[MethodImpl( AggressiveInlining )]
	public static float Single( ulong[] v, ref Frame i ) => typeof( S ) == typeof( Written ) ? Fp.F32( v[26] ) : typeof( S ) == typeof( Fetched ) ? i.S13 = Fp.F32( v[26] ) : i.S13;

	[MethodImpl( AggressiveInlining )]
	public static void SetSingle( ulong[] v, ref Frame i, float value )
	{
		i.S13 = value;
		if ( typeof( S ) != typeof( Held ) )
			Vector.Set( v, 13, Fp.Bits( value ), 0 );
	}
}

public struct HolderS14<S> : IIndex where S : struct
{
	public static bool IsHeld { [MethodImpl( AggressiveInlining )] get => true; }

	[MethodImpl( AggressiveInlining )]
	public static ulong Bits<L>( ulong[] v, ref Frame i ) where L : struct, ILane => Fp.Bits( Single( v, ref i ) );

	[MethodImpl( AggressiveInlining )]
	public static void SetBits( ulong[] v, ref Frame i, ulong value ) => SetSingle( v, ref i, Fp.F32( value ) );

	[MethodImpl( AggressiveInlining )]
	public static float Single( ulong[] v, ref Frame i ) => typeof( S ) == typeof( Written ) ? Fp.F32( v[28] ) : typeof( S ) == typeof( Fetched ) ? i.S14 = Fp.F32( v[28] ) : i.S14;

	[MethodImpl( AggressiveInlining )]
	public static void SetSingle( ulong[] v, ref Frame i, float value )
	{
		i.S14 = value;
		if ( typeof( S ) != typeof( Held ) )
			Vector.Set( v, 14, Fp.Bits( value ), 0 );
	}
}

public struct HolderS15<S> : IIndex where S : struct
{
	public static bool IsHeld { [MethodImpl( AggressiveInlining )] get => true; }

	[MethodImpl( AggressiveInlining )]
	public static ulong Bits<L>( ulong[] v, ref Frame i ) where L : struct, ILane => Fp.Bits( Single( v, ref i ) );

	[MethodImpl( AggressiveInlining )]
	public static void SetBits( ulong[] v, ref Frame i, ulong value ) => SetSingle( v, ref i, Fp.F32( value ) );

	[MethodImpl( AggressiveInlining )]
	public static float Single( ulong[] v, ref Frame i ) => typeof( S ) == typeof( Written ) ? Fp.F32( v[30] ) : typeof( S ) == typeof( Fetched ) ? i.S15 = Fp.F32( v[30] ) : i.S15;

	[MethodImpl( AggressiveInlining )]
	public static void SetSingle( ulong[] v, ref Frame i, float value )
	{
		i.S15 = value;
		if ( typeof( S ) != typeof( Held ) )
			Vector.Set( v, 15, Fp.Bits( value ), 0 );
	}
}

public struct HolderS16<S> : IIndex where S : struct
{
	public static bool IsHeld { [MethodImpl( AggressiveInlining )] get => true; }

	[MethodImpl( AggressiveInlining )]
	public static ulong Bits<L>( ulong[] v, ref Frame i ) where L : struct, ILane => Fp.Bits( Single( v, ref i ) );

	[MethodImpl( AggressiveInlining )]
	public static void SetBits( ulong[] v, ref Frame i, ulong value ) => SetSingle( v, ref i, Fp.F32( value ) );

	[MethodImpl( AggressiveInlining )]
	public static float Single( ulong[] v, ref Frame i ) => typeof( S ) == typeof( Written ) ? Fp.F32( v[32] ) : typeof( S ) == typeof( Fetched ) ? i.S16 = Fp.F32( v[32] ) : i.S16;

	[MethodImpl( AggressiveInlining )]
	public static void SetSingle( ulong[] v, ref Frame i, float value )
	{
		i.S16 = value;
		if ( typeof( S ) != typeof( Held ) )
			Vector.Set( v, 16, Fp.Bits( value ), 0 );
	}
}

public struct HolderS17<S> : IIndex where S : struct
{
	public static bool IsHeld { [MethodImpl( AggressiveInlining )] get => true; }

	[MethodImpl( AggressiveInlining )]
	public static ulong Bits<L>( ulong[] v, ref Frame i ) where L : struct, ILane => Fp.Bits( Single( v, ref i ) );

	[MethodImpl( AggressiveInlining )]
	public static void SetBits( ulong[] v, ref Frame i, ulong value ) => SetSingle( v, ref i, Fp.F32( value ) );

	[MethodImpl( AggressiveInlining )]
	public static float Single( ulong[] v, ref Frame i ) => typeof( S ) == typeof( Written ) ? Fp.F32( v[34] ) : typeof( S ) == typeof( Fetched ) ? i.S17 = Fp.F32( v[34] ) : i.S17;

	[MethodImpl( AggressiveInlining )]
	public static void SetSingle( ulong[] v, ref Frame i, float value )
	{
		i.S17 = value;
		if ( typeof( S ) != typeof( Held ) )
			Vector.Set( v, 17, Fp.Bits( value ), 0 );
	}
}

public struct HolderS18<S> : IIndex where S : struct
{
	public static bool IsHeld { [MethodImpl( AggressiveInlining )] get => true; }

	[MethodImpl( AggressiveInlining )]
	public static ulong Bits<L>( ulong[] v, ref Frame i ) where L : struct, ILane => Fp.Bits( Single( v, ref i ) );

	[MethodImpl( AggressiveInlining )]
	public static void SetBits( ulong[] v, ref Frame i, ulong value ) => SetSingle( v, ref i, Fp.F32( value ) );

	[MethodImpl( AggressiveInlining )]
	public static float Single( ulong[] v, ref Frame i ) => typeof( S ) == typeof( Written ) ? Fp.F32( v[36] ) : typeof( S ) == typeof( Fetched ) ? i.S18 = Fp.F32( v[36] ) : i.S18;

	[MethodImpl( AggressiveInlining )]
	public static void SetSingle( ulong[] v, ref Frame i, float value )
	{
		i.S18 = value;
		if ( typeof( S ) != typeof( Held ) )
			Vector.Set( v, 18, Fp.Bits( value ), 0 );
	}
}

public struct HolderS19<S> : IIndex where S : struct
{
	public static bool IsHeld { [MethodImpl( AggressiveInlining )] get => true; }

	[MethodImpl( AggressiveInlining )]
	public static ulong Bits<L>( ulong[] v, ref Frame i ) where L : struct, ILane => Fp.Bits( Single( v, ref i ) );

	[MethodImpl( AggressiveInlining )]
	public static void SetBits( ulong[] v, ref Frame i, ulong value ) => SetSingle( v, ref i, Fp.F32( value ) );

	[MethodImpl( AggressiveInlining )]
	public static float Single( ulong[] v, ref Frame i ) => typeof( S ) == typeof( Written ) ? Fp.F32( v[38] ) : typeof( S ) == typeof( Fetched ) ? i.S19 = Fp.F32( v[38] ) : i.S19;

	[MethodImpl( AggressiveInlining )]
	public static void SetSingle( ulong[] v, ref Frame i, float value )
	{
		i.S19 = value;
		if ( typeof( S ) != typeof( Held ) )
			Vector.Set( v, 19, Fp.Bits( value ), 0 );
	}
}

public struct HolderS20<S> : IIndex where S : struct
{
	public static bool IsHeld { [MethodImpl( AggressiveInlining )] get => true; }

	[MethodImpl( AggressiveInlining )]
	public static ulong Bits<L>( ulong[] v, ref Frame i ) where L : struct, ILane => Fp.Bits( Single( v, ref i ) );

	[MethodImpl( AggressiveInlining )]
	public static void SetBits( ulong[] v, ref Frame i, ulong value ) => SetSingle( v, ref i, Fp.F32( value ) );

	[MethodImpl( AggressiveInlining )]
	public static float Single( ulong[] v, ref Frame i ) => typeof( S ) == typeof( Written ) ? Fp.F32( v[40] ) : typeof( S ) == typeof( Fetched ) ? i.S20 = Fp.F32( v[40] ) : i.S20;

	[MethodImpl( AggressiveInlining )]
	public static void SetSingle( ulong[] v, ref Frame i, float value )
	{
		i.S20 = value;
		if ( typeof( S ) != typeof( Held ) )
			Vector.Set( v, 20, Fp.Bits( value ), 0 );
	}
}

public struct HolderS21<S> : IIndex where S : struct
{
	public static bool IsHeld { [MethodImpl( AggressiveInlining )] get => true; }

	[MethodImpl( AggressiveInlining )]
	public static ulong Bits<L>( ulong[] v, ref Frame i ) where L : struct, ILane => Fp.Bits( Single( v, ref i ) );

	[MethodImpl( AggressiveInlining )]
	public static void SetBits( ulong[] v, ref Frame i, ulong value ) => SetSingle( v, ref i, Fp.F32( value ) );

	[MethodImpl( AggressiveInlining )]
	public static float Single( ulong[] v, ref Frame i ) => typeof( S ) == typeof( Written ) ? Fp.F32( v[42] ) : typeof( S ) == typeof( Fetched ) ? i.S21 = Fp.F32( v[42] ) : i.S21;

	[MethodImpl( AggressiveInlining )]
	public static void SetSingle( ulong[] v, ref Frame i, float value )
	{
		i.S21 = value;
		if ( typeof( S ) != typeof( Held ) )
			Vector.Set( v, 21, Fp.Bits( value ), 0 );
	}
}

public struct HolderS22<S> : IIndex where S : struct
{
	public static bool IsHeld { [MethodImpl( AggressiveInlining )] get => true; }

	[MethodImpl( AggressiveInlining )]
	public static ulong Bits<L>( ulong[] v, ref Frame i ) where L : struct, ILane => Fp.Bits( Single( v, ref i ) );

	[MethodImpl( AggressiveInlining )]
	public static void SetBits( ulong[] v, ref Frame i, ulong value ) => SetSingle( v, ref i, Fp.F32( value ) );

	[MethodImpl( AggressiveInlining )]
	public static float Single( ulong[] v, ref Frame i ) => typeof( S ) == typeof( Written ) ? Fp.F32( v[44] ) : typeof( S ) == typeof( Fetched ) ? i.S22 = Fp.F32( v[44] ) : i.S22;

	[MethodImpl( AggressiveInlining )]
	public static void SetSingle( ulong[] v, ref Frame i, float value )
	{
		i.S22 = value;
		if ( typeof( S ) != typeof( Held ) )
			Vector.Set( v, 22, Fp.Bits( value ), 0 );
	}
}

public struct HolderS23<S> : IIndex where S : struct
{
	public static bool IsHeld { [MethodImpl( AggressiveInlining )] get => true; }

	[MethodImpl( AggressiveInlining )]
	public static ulong Bits<L>( ulong[] v, ref Frame i ) where L : struct, ILane => Fp.Bits( Single( v, ref i ) );

	[MethodImpl( AggressiveInlining )]
	public static void SetBits( ulong[] v, ref Frame i, ulong value ) => SetSingle( v, ref i, Fp.F32( value ) );

	[MethodImpl( AggressiveInlining )]
	public static float Single( ulong[] v, ref Frame i ) => typeof( S ) == typeof( Written ) ? Fp.F32( v[46] ) : typeof( S ) == typeof( Fetched ) ? i.S23 = Fp.F32( v[46] ) : i.S23;

	[MethodImpl( AggressiveInlining )]
	public static void SetSingle( ulong[] v, ref Frame i, float value )
	{
		i.S23 = value;
		if ( typeof( S ) != typeof( Held ) )
			Vector.Set( v, 23, Fp.Bits( value ), 0 );
	}
}

public struct HolderS24<S> : IIndex where S : struct
{
	public static bool IsHeld { [MethodImpl( AggressiveInlining )] get => true; }

	[MethodImpl( AggressiveInlining )]
	public static ulong Bits<L>( ulong[] v, ref Frame i ) where L : struct, ILane => Fp.Bits( Single( v, ref i ) );

	[MethodImpl( AggressiveInlining )]
	public static void SetBits( ulong[] v, ref Frame i, ulong value ) => SetSingle( v, ref i, Fp.F32( value ) );

	[MethodImpl( AggressiveInlining )]
	public static float Single( ulong[] v, ref Frame i ) => typeof( S ) == typeof( Written ) ? Fp.F32( v[48] ) : typeof( S ) == typeof( Fetched ) ? i.S24 = Fp.F32( v[48] ) : i.S24;

	[MethodImpl( AggressiveInlining )]
	public static void SetSingle( ulong[] v, ref Frame i, float value )
	{
		i.S24 = value;
		if ( typeof( S ) != typeof( Held ) )
			Vector.Set( v, 24, Fp.Bits( value ), 0 );
	}
}

public struct HolderS25<S> : IIndex where S : struct
{
	public static bool IsHeld { [MethodImpl( AggressiveInlining )] get => true; }

	[MethodImpl( AggressiveInlining )]
	public static ulong Bits<L>( ulong[] v, ref Frame i ) where L : struct, ILane => Fp.Bits( Single( v, ref i ) );

	[MethodImpl( AggressiveInlining )]
	public static void SetBits( ulong[] v, ref Frame i, ulong value ) => SetSingle( v, ref i, Fp.F32( value ) );

	[MethodImpl( AggressiveInlining )]
	public static float Single( ulong[] v, ref Frame i ) => typeof( S ) == typeof( Written ) ? Fp.F32( v[50] ) : typeof( S ) == typeof( Fetched ) ? i.S25 = Fp.F32( v[50] ) : i.S25;

	[MethodImpl( AggressiveInlining )]
	public static void SetSingle( ulong[] v, ref Frame i, float value )
	{
		i.S25 = value;
		if ( typeof( S ) != typeof( Held ) )
			Vector.Set( v, 25, Fp.Bits( value ), 0 );
	}
}

public struct HolderS26<S> : IIndex where S : struct
{
	public static bool IsHeld { [MethodImpl( AggressiveInlining )] get => true; }

	[MethodImpl( AggressiveInlining )]
	public static ulong Bits<L>( ulong[] v, ref Frame i ) where L : struct, ILane => Fp.Bits( Single( v, ref i ) );

	[MethodImpl( AggressiveInlining )]
	public static void SetBits( ulong[] v, ref Frame i, ulong value ) => SetSingle( v, ref i, Fp.F32( value ) );

	[MethodImpl( AggressiveInlining )]
	public static float Single( ulong[] v, ref Frame i ) => typeof( S ) == typeof( Written ) ? Fp.F32( v[52] ) : typeof( S ) == typeof( Fetched ) ? i.S26 = Fp.F32( v[52] ) : i.S26;

	[MethodImpl( AggressiveInlining )]
	public static void SetSingle( ulong[] v, ref Frame i, float value )
	{
		i.S26 = value;
		if ( typeof( S ) != typeof( Held ) )
			Vector.Set( v, 26, Fp.Bits( value ), 0 );
	}
}

public struct HolderS27<S> : IIndex where S : struct
{
	public static bool IsHeld { [MethodImpl( AggressiveInlining )] get => true; }

	[MethodImpl( AggressiveInlining )]
	public static ulong Bits<L>( ulong[] v, ref Frame i ) where L : struct, ILane => Fp.Bits( Single( v, ref i ) );

	[MethodImpl( AggressiveInlining )]
	public static void SetBits( ulong[] v, ref Frame i, ulong value ) => SetSingle( v, ref i, Fp.F32( value ) );

	[MethodImpl( AggressiveInlining )]
	public static float Single( ulong[] v, ref Frame i ) => typeof( S ) == typeof( Written ) ? Fp.F32( v[54] ) : typeof( S ) == typeof( Fetched ) ? i.S27 = Fp.F32( v[54] ) : i.S27;

	[MethodImpl( AggressiveInlining )]
	public static void SetSingle( ulong[] v, ref Frame i, float value )
	{
		i.S27 = value;
		if ( typeof( S ) != typeof( Held ) )
			Vector.Set( v, 27, Fp.Bits( value ), 0 );
	}
}

public struct HolderS28<S> : IIndex where S : struct
{
	public static bool IsHeld { [MethodImpl( AggressiveInlining )] get => true; }

	[MethodImpl( AggressiveInlining )]
	public static ulong Bits<L>( ulong[] v, ref Frame i ) where L : struct, ILane => Fp.Bits( Single( v, ref i ) );

	[MethodImpl( AggressiveInlining )]
	public static void SetBits( ulong[] v, ref Frame i, ulong value ) => SetSingle( v, ref i, Fp.F32( value ) );

	[MethodImpl( AggressiveInlining )]
	public static float Single( ulong[] v, ref Frame i ) => typeof( S ) == typeof( Written ) ? Fp.F32( v[56] ) : typeof( S ) == typeof( Fetched ) ? i.S28 = Fp.F32( v[56] ) : i.S28;

	[MethodImpl( AggressiveInlining )]
	public static void SetSingle( ulong[] v, ref Frame i, float value )
	{
		i.S28 = value;
		if ( typeof( S ) != typeof( Held ) )
			Vector.Set( v, 28, Fp.Bits( value ), 0 );
	}
}

public struct HolderS29<S> : IIndex where S : struct
{
	public static bool IsHeld { [MethodImpl( AggressiveInlining )] get => true; }

	[MethodImpl( AggressiveInlining )]
	public static ulong Bits<L>( ulong[] v, ref Frame i ) where L : struct, ILane => Fp.Bits( Single( v, ref i ) );

	[MethodImpl( AggressiveInlining )]
	public static void SetBits( ulong[] v, ref Frame i, ulong value ) => SetSingle( v, ref i, Fp.F32( value ) );

	[MethodImpl( AggressiveInlining )]
	public static float Single( ulong[] v, ref Frame i ) => typeof( S ) == typeof( Written ) ? Fp.F32( v[58] ) : typeof( S ) == typeof( Fetched ) ? i.S29 = Fp.F32( v[58] ) : i.S29;

	[MethodImpl( AggressiveInlining )]
	public static void SetSingle( ulong[] v, ref Frame i, float value )
	{
		i.S29 = value;
		if ( typeof( S ) != typeof( Held ) )
			Vector.Set( v, 29, Fp.Bits( value ), 0 );
	}
}

public struct HolderS30<S> : IIndex where S : struct
{
	public static bool IsHeld { [MethodImpl( AggressiveInlining )] get => true; }

	[MethodImpl( AggressiveInlining )]
	public static ulong Bits<L>( ulong[] v, ref Frame i ) where L : struct, ILane => Fp.Bits( Single( v, ref i ) );

	[MethodImpl( AggressiveInlining )]
	public static void SetBits( ulong[] v, ref Frame i, ulong value ) => SetSingle( v, ref i, Fp.F32( value ) );

	[MethodImpl( AggressiveInlining )]
	public static float Single( ulong[] v, ref Frame i ) => typeof( S ) == typeof( Written ) ? Fp.F32( v[60] ) : typeof( S ) == typeof( Fetched ) ? i.S30 = Fp.F32( v[60] ) : i.S30;

	[MethodImpl( AggressiveInlining )]
	public static void SetSingle( ulong[] v, ref Frame i, float value )
	{
		i.S30 = value;
		if ( typeof( S ) != typeof( Held ) )
			Vector.Set( v, 30, Fp.Bits( value ), 0 );
	}
}

public struct HolderS31<S> : IIndex where S : struct
{
	public static bool IsHeld { [MethodImpl( AggressiveInlining )] get => true; }

	[MethodImpl( AggressiveInlining )]
	public static ulong Bits<L>( ulong[] v, ref Frame i ) where L : struct, ILane => Fp.Bits( Single( v, ref i ) );

	[MethodImpl( AggressiveInlining )]
	public static void SetBits( ulong[] v, ref Frame i, ulong value ) => SetSingle( v, ref i, Fp.F32( value ) );

	[MethodImpl( AggressiveInlining )]
	public static float Single( ulong[] v, ref Frame i ) => typeof( S ) == typeof( Written ) ? Fp.F32( v[62] ) : typeof( S ) == typeof( Fetched ) ? i.S31 = Fp.F32( v[62] ) : i.S31;

	[MethodImpl( AggressiveInlining )]
	public static void SetSingle( ulong[] v, ref Frame i, float value )
	{
		i.S31 = value;
		if ( typeof( S ) != typeof( Held ) )
			Vector.Set( v, 31, Fp.Bits( value ), 0 );
	}
}
