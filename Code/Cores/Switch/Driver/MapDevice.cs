namespace Emulotl.Switch;

public sealed class MapDevice( MemoryMaps maps ) : DriverDevice
{
	private const uint NotFreedYet = 1;

	public override uint Control( uint request, Span<byte> data, ReadOnlySpan<byte> input, Span<byte> output )
	{
		switch ( request & 0xFFFF )
		{
			case 0x0101:
				if ( Read( data, 0 ) == 0 )
					return DriverResult.BadParameter;
				Write( data, 4, maps.Create( Read( data, 0 ) + GuestMemory.PageMask & ~(uint)GuestMemory.PageMask ).Handle );
				return DriverResult.Success;
			case 0x0103:
				if ( maps.GetById( Read( data, 0 ) ) is not { } shared )
					return DriverResult.BadParameter;
				shared.Users++;
				Write( data, 4, shared.Handle );
				return DriverResult.Success;
			case 0x0104:
				return Allocate( data );
			case 0x0105:
				return Free( data );
			case 0x0109:
				return GetParameter( data );
			case 0x010E:
				if ( maps.Get( Read( data, 4 ) ) is not { } map )
					return DriverResult.BadParameter;
				Write( data, 0, map.Handle );
				return DriverResult.Success;
			default:
				return Unsupported( request );
		}
	}

	private uint Allocate( Span<byte> data )
	{
		if ( maps.Get( Read( data, 0 ) ) is not { } map )
			return DriverResult.BadParameter;

		map.Alignment = Math.Max( Read( data, 12 ), GuestMemory.PageSize );
		map.Kind = data[16];
		map.Address = ReadLong( data, 24 );
		map.IsAllocated = true;
		return DriverResult.Success;
	}

	private uint Free( Span<byte> data )
	{
		if ( maps.Get( Read( data, 0 ) ) is not { } map )
			return DriverResult.BadParameter;

		map.Users--;
		WriteLong( data, 8, map.Users == 0 ? map.Address : 0 );
		Write( data, 16, map.Size );
		Write( data, 20, map.Users == 0 ? 0 : NotFreedYet );
		if ( map.Users == 0 )
			maps.Remove( map );
		return DriverResult.Success;
	}

	private uint GetParameter( Span<byte> data )
	{
		if ( maps.Get( Read( data, 0 ) ) is not { } map )
			return DriverResult.BadParameter;

		uint? value = Read( data, 4 ) switch
		{
			1 => map.Size,
			2 => map.Alignment,
			4 => 0x40000000,
			5 => map.Kind,
			_ => null,
		};

		if ( value is not { } known )
			return DriverResult.BadParameter;

		Write( data, 8, known );
		return DriverResult.Success;
	}
}
