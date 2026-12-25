namespace Emulotl.Switch;

public sealed class GpuControlDevice( Kernel kernel ) : DriverDevice
{
	private const uint CharacteristicsSize = 0xA0;
	private const int CharacteristicsOffset = 16;

	private static readonly uint[] ZcullInfo = [0x20, 0x20, 0x400, 0x800, 0x20, 0x20, 0xC0, 0x20, 0x40, 0x10];

	private static readonly uint[] Characteristics =
	[
		0x120, 0xB, 0xA1, 1, 0x40000, 0, 0, 0, 2, 0x20, 0x20000, 0x20000, 0x1B, 0x30000, 1, 0x503, 0x503, 0x80, 0x28, 0,
		0x55, 0, 0x902D, 0xB197, 0xB1C0, 0xB06F, 0xA140, 0xB0B5, 1, 0, 2, 1, 0, 1, 0x21D70, 0, 0x30326D67, 0x62, 0, 0,
	];

	private readonly KernelEvent _error = new( kernel );
	private readonly KernelEvent _other = new( kernel );

	public override uint Control( uint request, Span<byte> data, ReadOnlySpan<byte> input, Span<byte> output )
	{
		switch ( request & 0xFFFF )
		{
			case 0x4701:
				Write( data, 0, 1 );
				return DriverResult.Success;
			case 0x4702:
				for ( int i = 0; i < ZcullInfo.Length; i++ )
					Write( data, i * 4, ZcullInfo[i] );
				return DriverResult.Success;
			case 0x4703:
				return DriverResult.Success;
			case 0x4705:
				WriteLong( data, 0, CharacteristicsSize );
				CopyCharacteristics( data[CharacteristicsOffset..] );
				CopyCharacteristics( output );
				return DriverResult.Success;
			case 0x4706:
				if ( Read( data, 0 ) == 0 )
					return DriverResult.Success;
				Write( data, 16, 3 );
				if ( output.Length >= 4 )
					Write( output, 0, 3 );
				return DriverResult.Success;
			case 0x4712:
				Write( data, 0, 2 );
				return DriverResult.Success;
			case 0x4713:
				data[..4].Clear();
				data[3] = 1;
				return DriverResult.Success;
			case 0x4714:
				Write( data, 0, 7 );
				Write( data, 4, 1 );
				return DriverResult.Success;
			case 0x471C:
				WriteLong( data, 0, (ulong)kernel.Time * 1000 / 1020 );
				return DriverResult.Success;
			default:
				return Unsupported( request );
		}
	}

	private static void CopyCharacteristics( Span<byte> target )
	{
		for ( int i = 0; i < Characteristics.Length && i * 4 + 4 <= target.Length; i++ )
			Write( target, i * 4, Characteristics[i] );
	}

	public override KernelEvent GetEvent( uint id ) => id switch
	{
		1 => _error,
		2 => _other,
		_ => null,
	};
}
