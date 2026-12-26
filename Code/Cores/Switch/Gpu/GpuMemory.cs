using System.Buffers.Binary;

namespace Emulotl.Switch;

public sealed class GpuMemory( GuestMemory memory )
{
	private const int TableBits = 14;
	private const int TableSize = 1 << TableBits;
	private const int PageMask = GuestMemory.PageMask;
	private const int KindShift = 24;
	private const ulong AddressMask = (1UL << TableBits * 2 + GuestMemory.PageBits) - 1;

	private readonly uint[][] _tables = new uint[TableSize][];

	public GuestMemory Guest => memory;
	public int Version { get; private set; }
	public int Changes { get; private set; }

	public void Observe() => Changes = memory.Changes;

	public void Map( ulong address, ulong source, ulong size, byte kind )
	{
		for ( ulong at = 0; at < size; at += GuestMemory.PageSize )
			Set( address + at, (uint)(source + at >> GuestMemory.PageBits) + 1 | (uint)kind << KindShift );
		Version++;
	}

	public void Unmap( ulong address, ulong size )
	{
		for ( ulong at = 0; at < size; at += GuestMemory.PageSize )
			Set( address + at, 0 );
		Version++;
	}

	private void Set( ulong address, uint entry )
	{
		ulong page = (address & AddressMask) >> GuestMemory.PageBits;
		(_tables[page >> TableBits] ??= new uint[TableSize])[page & TableSize - 1] = entry;
	}

	private uint Find( ulong address )
	{
		ulong page = (address & AddressMask) >> GuestMemory.PageBits;
		return _tables[page >> TableBits] is { } table ? table[page & TableSize - 1] : 0;
	}

	public byte GetKind( ulong address ) => (byte)(Find( address ) >> KindShift);

	public bool IsMapped( ulong address ) => Find( address ) != 0;

	public bool TryTranslate( ulong address, out ulong source )
	{
		uint entry = Find( address );
		source = (ulong)((entry & (1u << KindShift) - 1) - 1) << GuestMemory.PageBits | address & PageMask;
		return entry != 0;
	}

	public uint Read32( ulong address ) => TryTranslate( address, out ulong source ) ? memory.Read32( source ) : 0;

	public ulong Read64( ulong address ) => Read32( address ) | (ulong)Read32( address + 4 ) << 32;

	public void Write32( ulong address, uint value )
	{
		if ( !TryTranslate( address, out ulong source ) )
			return;

		memory.Write32( source, value );
		Observe();
	}

	public void Write64( ulong address, ulong value )
	{
		Write32( address, (uint)value );
		Write32( address + 4, (uint)(value >> 32) );
	}

	public void Read( ulong address, Span<byte> target )
	{
		while ( target.Length > 0 )
		{
			int count = Math.Min( target.Length, GuestMemory.PageSize - ((int)address & PageMask) );
			if ( TryTranslate( address, out ulong source ) )
				memory.Read( source, target[..count] );
			else
				target[..count].Clear();
			target = target[count..];
			address += (ulong)count;
		}
	}

	public void Write( ulong address, ReadOnlySpan<byte> source )
	{
		while ( source.Length > 0 )
		{
			int count = Math.Min( source.Length, GuestMemory.PageSize - ((int)address & PageMask) );
			if ( TryTranslate( address, out ulong target ) )
				memory.Write( target, source[..count] );
			source = source[count..];
			address += (ulong)count;
		}

		Observe();
	}

	public void FillUnseen( ulong address, int count, uint value )
	{
		while ( count > 0 )
		{
			int length = Math.Min( count, GuestMemory.PageSize - ((int)address & PageMask) >> 2 );
			if ( TryTranslate( address, out ulong source ) )
			{
				Span<byte> page = memory.Slice( source, (ulong)length * 4 );
				for ( int i = 0; i < page.Length; i += 4 )
					BinaryPrimitives.WriteUInt32LittleEndian( page[i..], value );
			}

			count -= length;
			address += (ulong)length * 4;
		}
	}

	public void ReadWords( ulong address, uint[] target, int start, int count )
	{
		while ( count > 0 )
		{
			int length = Math.Min( count, GuestMemory.PageSize - ((int)address & PageMask) >> 2 );
			if ( TryTranslate( address, out ulong source ) )
				memory.CopyWords( source, target, start, length );
			else
				target.AsSpan( start, length ).Clear();
			start += length;
			count -= length;
			address += (ulong)length * 4;
		}
	}

	public void ReadWords( ulong address, Span<uint> target )
	{
		while ( target.Length > 0 )
		{
			int count = Math.Min( target.Length, GuestMemory.PageSize - ((int)address & PageMask) >> 2 );
			if ( TryTranslate( address, out ulong source ) )
			{
				ReadOnlySpan<byte> page = memory.Slice( source, (ulong)count * 4 );
				for ( int i = 0; i < count; i++ )
					target[i] = BinaryPrimitives.ReadUInt32LittleEndian( page[(i * 4)..] );
			}
			else
			{
				target[..count].Clear();
			}

			target = target[count..];
			address += (ulong)count * 4;
		}
	}
}
