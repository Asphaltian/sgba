using System.Numerics;

namespace Emulotl.Switch;

public readonly record struct SampleGrid( int X, int Y )
{
	public const int HostLimit = 8;

	public static SampleGrid Single => new( 1, 1 );

	public int Count => X * Y;
	public int HostCount => Math.Min( Count, HostLimit );
	public int CountBits => BitOperations.Log2( (uint)Count );

	public static SampleGrid FromMode( uint mode ) => mode switch
	{
		2 => new SampleGrid( 2, 2 ),
		4 => new SampleGrid( 4, 2 ),
		5 => new SampleGrid( 2, 1 ),
		6 => new SampleGrid( 4, 4 ),
		_ => Single,
	};

	public static MultisampleAmount GetAmount( int count ) => count switch
	{
		2 => MultisampleAmount.Multisample2x,
		4 => MultisampleAmount.Multisample4x,
		8 => MultisampleAmount.Multisample8x,
		_ => MultisampleAmount.MultisampleNone,
	};
}
