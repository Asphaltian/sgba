namespace Emulotl.Switch;

public sealed class GpuSpaceDevice( Driver driver, GuestMemory memory ) : DriverDevice
{
	private const uint FixedAddress = 1;
	private const uint ReplaceRange = 0x100;
	private const uint SmallPageSize = 0x1000;
	private const uint BigPageSize = 0x10000;
	private const ulong FirstAddress = 1UL << 32;
	private const ulong SmallLimit = 1UL << 34;
	private const ulong LastAddress = 1UL << 37;
	private const int RemapEntrySize = 20;
	private const uint OutOfMemory = 3;

	private readonly SortedList<ulong, ulong> _used = new();
	private readonly Dictionary<ulong, Mapping> _mappings = new();
	private readonly QueuedSpace _space = new( new GpuMemory( memory ), driver.Queue );

	private readonly record struct Mapping( ulong Size, ulong Source, bool IsAllocated );

	public override uint Control( uint request, Span<byte> data, ReadOnlySpan<byte> input, Span<byte> output )
	{
		switch ( request & 0xFFFF )
		{
			case 0x4101:
				if ( driver.Find( Read( data, 0 ) ) is not GpuChannelDevice channel )
					return DriverResult.BadParameter;
				channel.Channel.Memory = _space.Memory;
				return DriverResult.Success;
			case 0x4102:
				return Reserve( data );
			case 0x4103:
				return Free( data );
			case 0x4105:
				return Unmap( data );
			case 0x4106:
				return Map( data );
			case 0x4108:
				return GetRegions( data, output );
			case 0x4109:
				return DriverResult.Success;
			case 0x4114:
				return Remap( data );
			default:
				return Unsupported( request );
		}
	}

	private uint Reserve( Span<byte> data )
	{
		ulong size = (ulong)Read( data, 0 ) * Read( data, 4 );
		ulong address = ReadLong( data, 16 );
		if ( (Read( data, 8 ) & FixedAddress) == 0 )
			address = FindFree( size, address );
		else if ( !IsFree( address, size ) )
			address = 0;
		WriteLong( data, 16, address );
		if ( address == 0 )
			return OutOfMemory;

		_used[address] = size;
		return DriverResult.Success;
	}

	private uint Free( Span<byte> data )
	{
		ulong address = ReadLong( data, 0 );
		if ( !_used.Remove( address, out ulong size ) )
			return DriverResult.BadParameter;

		_space.Unmap( address, size );
		return DriverResult.Success;
	}

	private uint Unmap( Span<byte> data )
	{
		ulong address = ReadLong( data, 0 );
		if ( _mappings.Remove( address, out Mapping mapping ) && mapping.IsAllocated )
		{
			_used.Remove( address );
			_space.Unmap( address, mapping.Size );
		}

		return DriverResult.Success;
	}

	private uint Map( Span<byte> data )
	{
		uint flags = Read( data, 0 );
		byte kind = data[4];
		ulong offset = ReadLong( data, 16 );
		ulong size = ReadLong( data, 24 );
		ulong address = ReadLong( data, 32 );
		if ( (flags & ReplaceRange) != 0 )
		{
			if ( FindMapping( address ) is not { } existing )
				return DriverResult.BadParameter;

			_space.Map( address + offset, existing.Source + offset, size, kind );
			return DriverResult.Success;
		}

		if ( driver.Maps.Get( Read( data, 8 ) ) is not { } map )
			return DriverResult.BadParameter;

		if ( size == 0 )
			size = map.Size;
		bool isAllocated = (flags & FixedAddress) == 0;
		if ( isAllocated )
		{
			uint pageSize = Read( data, 12 );
			address = FindFree( size, pageSize == 0 ? map.Alignment : pageSize );
			if ( address == 0 )
				return DriverResult.BadParameter;

			_used[address] = size;
			WriteLong( data, 32, address );
		}

		_space.Map( address, map.Address + offset, size, kind );
		_mappings[address] = new Mapping( size, map.Address + offset, isAllocated );
		return DriverResult.Success;
	}

	private Mapping? FindMapping( ulong address )
	{
		foreach ( (ulong start, Mapping mapping) in _mappings )
		{
			if ( address >= start && address < start + mapping.Size )
				return mapping;
		}

		return null;
	}

	private uint Remap( Span<byte> data )
	{
		for ( ; data.Length >= RemapEntrySize; data = data[RemapEntrySize..] )
		{
			uint handle = Read( data, 4 );
			ulong address = (ulong)Read( data, 12 ) << 16;
			ulong size = (ulong)Read( data, 16 ) << 16;
			if ( handle == 0 )
			{
				_space.Unmap( address, size );
				continue;
			}

			if ( driver.Maps.Get( handle ) is not { } map )
				return DriverResult.BadParameter;

			_space.Map( address, map.Address + ((ulong)Read( data, 8 ) << 16), size, data[2] );
		}

		return DriverResult.Success;
	}

	private static uint GetRegions( Span<byte> data, Span<byte> output )
	{
		WriteRegions( data[16..] );
		WriteRegions( output );
		Write( data, 8, 48 );
		return DriverResult.Success;
	}

	private static void WriteRegions( Span<byte> target )
	{
		if ( target.Length < 48 )
			return;

		WriteLong( target, 0, FirstAddress );
		WriteLong( target, 8, SmallPageSize );
		WriteLong( target, 16, (SmallLimit - FirstAddress) / SmallPageSize );
		WriteLong( target, 24, SmallLimit );
		WriteLong( target, 32, BigPageSize );
		WriteLong( target, 40, (LastAddress - SmallLimit) / BigPageSize );
	}

	private bool IsFree( ulong address, ulong size )
	{
		foreach ( (ulong start, ulong length) in _used )
		{
			if ( start < address + size && address < start + length )
				return false;
		}

		return true;
	}

	private ulong FindFree( ulong size, ulong alignment )
	{
		alignment = Math.Max( alignment, SmallPageSize );
		ulong address = FirstAddress;
		foreach ( (ulong start, ulong length) in _used )
		{
			address = address + alignment - 1 & ~(alignment - 1);
			if ( address + size <= start )
				return address;
			address = Math.Max( address, start + length );
		}

		address = address + alignment - 1 & ~(alignment - 1);
		return address + size <= LastAddress ? address : 0;
	}
}
