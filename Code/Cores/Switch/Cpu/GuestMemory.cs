using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Threading;
using static System.Runtime.CompilerServices.MethodImplOptions;

namespace Emulotl.Switch;

public sealed class GuestMemory
{
	public const int PageBits = 12;
	public const int PageSize = 1 << PageBits;
	public const int PageMask = PageSize - 1;
	public const int Unmapped = int.MinValue | 1;
	public const int Untouched = int.MinValue | 2;
	public const int LowSize = int.MaxValue & ~PageMask;
	public const long HighStart = 1L << 31;

	private const ulong AddressMask = (1UL << 56) - 1;
	private const int ChunkPages = 16;
	private const int NotBacked = 3;
	private const int WritesBits = 10;
	private const int WritesMask = (1 << WritesBits) - 1;

	public readonly int[] Map;

	private readonly int[] _writable;
	private readonly int[] _versions;
	private readonly PageWrites[][] _writes;
	private readonly byte[] _low;
	private readonly int _highSize;
	private readonly SafePoint[] _safePoints;
	private byte[] _high = [];
	private int _version;
	private int _settled;

	public object MapLock { get; } = new();
	public ExclusiveMonitor Monitor { get; } = new();
	public ReadOnlySpan<SafePoint> SafePoints => _safePoints;
	public PageAllocator Pages { get; set; }
	public int Changes { get; private set; }
	public int LowPages => _low.Length >> PageBits;
	public int HighPages => _highSize >> PageBits;

	public GuestMemory( long size, int addressBits, int threads )
	{
		_safePoints = new SafePoint[threads];
		for ( int i = 0; i < threads; i++ )
			_safePoints[i] = new SafePoint();

		_low = new byte[Math.Min( size, LowSize )];
		_highSize = (int)(size - _low.Length);
		Map = new int[1 << (addressBits - PageBits)];
		_writable = new int[Map.Length];
		_versions = new int[Map.Length];
		_writes = new PageWrites[Map.Length >> WritesBits][];
		Array.Fill( Map, Unmapped );
		Array.Fill( _writable, Unmapped );
	}

	public Span<byte> GetPages( int place, int size ) => place < 0 ? new Span<byte>( _high, place & int.MaxValue, size ) : new Span<byte>( _low, place, size );

	public static bool IsBacked( int place ) => (place & NotBacked) == 0;

	public bool HasData( ulong address ) => address >> PageBits < (ulong)Map.Length && IsBacked( Map[(int)(address >> PageBits)] );

	public bool IsMapped( ulong address ) => address >> PageBits < (ulong)Map.Length && Map[(int)(address >> PageBits)] != Unmapped;

	public void MapPages( ulong address, int offset, int pages )
	{
		int first = (int)(address >> PageBits);
		lock ( MapLock )
		{
			Back( first, offset, pages );
			Forget( first, pages );
		}
	}

	private void Back( int first, int offset, int pages )
	{
		if ( offset < 0 && _high.Length == 0 )
			_high = new byte[_highSize];

		for ( int i = 0; i < pages; i++ )
			Map[first + i] = offset + (i << PageBits);
	}

	public void PromisePages( ulong address, int pages )
	{
		lock ( MapLock )
		{
			Array.Fill( Map, Untouched, (int)(address >> PageBits), pages );
			Forget( (int)(address >> PageBits), pages );
		}
	}

	public void UnmapPages( ulong address, int pages )
	{
		lock ( MapLock )
		{
			Array.Fill( Map, Unmapped, (int)(address >> PageBits), pages );
			Forget( (int)(address >> PageBits), pages );
		}
	}

	private void Forget( int first, int pages )
	{
		Array.Fill( _writable, Unmapped, first, pages );
		_version++;
		Array.Fill( _versions, _version, first, pages );
		Changes++;
	}

	public int Watch( ulong address, ulong size )
	{
		int last = (int)(address + size - 1 >> PageBits);
		int version = 0;
		bool isNew = false;
		for ( int page = (int)(address >> PageBits); page <= last; page++ )
		{
			if ( _writable[page] != Unmapped || FindWrites( page ) is { IsSeen: false } )
			{
				lock ( MapLock )
				{
					_writable[page] = Unmapped;
					_versions[page] = ++_version;
					if ( FindWrites( page ) is { } writes )
						writes.IsSeen = true;
				}

				isNew = true;
			}

			version = Math.Max( version, _versions[page] );
		}

		if ( isNew )
		{
			foreach ( SafePoint point in _safePoints )
				point.Watch();
		}

		return version;
	}

	public bool IsSettled( int version )
	{
		if ( version <= _settled )
			return true;
		foreach ( SafePoint point in _safePoints )
		{
			if ( !point.IsSettled )
				return false;
		}

		_settled = _version;
		return true;
	}

	public void Settle( int version )
	{
		while ( !IsSettled( version ) ) { }
	}

	private PageWrites FindWrites( int page ) => _writes[page >> WritesBits]?[page & WritesMask];

	public void Track( ulong address )
	{
		int page = (int)(address >> PageBits);
		lock ( MapLock )
		{
			PageWrites[] table = _writes[page >> WritesBits] ??= new PageWrites[1 << WritesBits];
			PageWrites writes = table[page & WritesMask] ??= new PageWrites();
			writes.Users++;
		}
	}

	public void Untrack( ulong address )
	{
		int page = (int)(address >> PageBits);
		lock ( MapLock )
		{
			if ( --FindWrites( page ).Users > 0 )
				return;

			_writes[page >> WritesBits][page & WritesMask] = null;
			_versions[page] = ++_version;
			Changes++;
		}
	}

	public void TakeWrites( ulong address, int size, int index, List<int> words )
	{
		lock ( MapLock )
			FindWrites( (int)(address >> PageBits) )?.Take( (int)address & PageMask, size, index, words );
	}

	private int TranslateWrite( ulong address, int size )
	{
		int offset = Translate( address );
		int page = (int)((address & AddressMask) >> PageBits);
		if ( FindWrites( page ) is null && _writable[page] != Unmapped )
			return offset;

		lock ( MapLock )
		{
			offset = Translate( address );
			if ( FindWrites( page ) is not { } writes )
			{
				_writable[page] = offset & ~PageMask;
				Changes++;
				return offset;
			}

			writes.Add( offset & PageMask, size );
			if ( writes.IsSeen )
				Changes++;
			writes.IsSeen = false;
		}

		return offset;
	}

	public int Translate( ulong address )
	{
		address &= AddressMask;
		ulong page = address >> PageBits;
		if ( page < (ulong)Map.Length )
		{
			int start = Map[(int)page];
			if ( start == Untouched )
				start = Touch( (int)page );
			if ( IsBacked( start ) )
				return start + (int)(address & PageMask);
		}

		throw new GuestFault( "Unmapped memory", address );
	}

	private int Touch( int page )
	{
		lock ( MapLock )
		{
			if ( Map[page] != Untouched )
				return Map[page];

			int chunk = page & -ChunkPages;
			if ( Map.AsSpan( chunk, ChunkPages ).ContainsAnyExcept( Untouched ) || !Pages.TryAllocate( ChunkPages, out int start ) )
			{
				if ( !Pages.TryAllocate( 1, out start ) )
					throw new GuestFault( "Out of memory", (ulong)page << PageBits );
				Back( page, start << PageBits, 1 );
				return Map[page];
			}

			Back( chunk, start << PageBits, ChunkPages );
			return Map[page];
		}
	}

	[MethodImpl( AggressiveInlining )]
	public byte Read8( ulong address )
	{
		int[] map = Map;
		byte[] ram = _low;
		uint page = (uint)(address >> PageBits);
		int offset = (int)address & PageMask;
		if ( page < (uint)map.Length && (ulong)(uint)(offset += map[page]) + 1 <= (ulong)(uint)ram.Length )
			return ram[offset];
		return ReadFar8( address );
	}

	[MethodImpl( AggressiveInlining )]
	public ushort Read16( ulong address )
	{
		int[] map = Map;
		byte[] ram = _low;
		uint page = (uint)(address >> PageBits);
		int offset = (int)address & PageMask;
		if ( page < (uint)map.Length && offset <= PageSize - 2 && (ulong)(uint)(offset += map[page]) + 2 <= (ulong)(uint)ram.Length )
			return BitConverter.ToUInt16( new ReadOnlySpan<byte>( ram, offset, 2 ) );
		return ReadFar16( address );
	}

	[MethodImpl( AggressiveInlining )]
	public uint Read32( ulong address )
	{
		int[] map = Map;
		byte[] ram = _low;
		uint page = (uint)(address >> PageBits);
		int offset = (int)address & PageMask;
		if ( page < (uint)map.Length && offset <= PageSize - 4 && (ulong)(uint)(offset += map[page]) + 4 <= (ulong)(uint)ram.Length )
			return BitConverter.ToUInt32( new ReadOnlySpan<byte>( ram, offset, 4 ) );
		return ReadFar32( address );
	}

	[MethodImpl( AggressiveInlining )]
	public ulong Read64( ulong address )
	{
		int[] map = Map;
		byte[] ram = _low;
		uint page = (uint)(address >> PageBits);
		int offset = (int)address & PageMask;
		if ( page < (uint)map.Length && offset <= PageSize - 8 && (ulong)(uint)(offset += map[page]) + 8 <= (ulong)(uint)ram.Length )
			return BitConverter.ToUInt64( new ReadOnlySpan<byte>( ram, offset, 8 ) );
		return ReadFar64( address );
	}

	[MethodImpl( AggressiveInlining )]
	public void Write8( ulong address, byte value )
	{
		int[] map = _writable;
		byte[] ram = _low;
		uint page = (uint)(address >> PageBits);
		int offset = (int)address & PageMask;
		if ( page < (uint)map.Length && (ulong)(uint)(offset += map[page]) + 1 <= (ulong)(uint)ram.Length )
			ram[offset] = value;
		else
			WriteFar8( address, value );
	}

	[MethodImpl( AggressiveInlining )]
	public void Write16( ulong address, ushort value )
	{
		int[] map = _writable;
		byte[] ram = _low;
		uint page = (uint)(address >> PageBits);
		int offset = (int)address & PageMask;
		if ( page < (uint)map.Length && offset <= PageSize - 2 && (ulong)(uint)(offset += map[page]) + 2 <= (ulong)(uint)ram.Length )
			BitConverter.TryWriteBytes( new Span<byte>( ram, offset, 2 ), value );
		else
			WriteFar16( address, value );
	}

	[MethodImpl( AggressiveInlining )]
	public void Write32( ulong address, uint value )
	{
		int[] map = _writable;
		byte[] ram = _low;
		uint page = (uint)(address >> PageBits);
		int offset = (int)address & PageMask;
		if ( page < (uint)map.Length && offset <= PageSize - 4 && (ulong)(uint)(offset += map[page]) + 4 <= (ulong)(uint)ram.Length )
			BitConverter.TryWriteBytes( new Span<byte>( ram, offset, 4 ), value );
		else
			WriteFar32( address, value );
	}

	[MethodImpl( AggressiveInlining )]
	public void Write64( ulong address, ulong value )
	{
		int[] map = _writable;
		byte[] ram = _low;
		uint page = (uint)(address >> PageBits);
		int offset = (int)address & PageMask;
		if ( page < (uint)map.Length && offset <= PageSize - 8 && (ulong)(uint)(offset += map[page]) + 8 <= (ulong)(uint)ram.Length )
			BitConverter.TryWriteBytes( new Span<byte>( ram, offset, 8 ), value );
		else
			WriteFar64( address, value );
	}

	[MethodImpl( AggressiveInlining )]
	public void ReadPair32( ulong address, out ulong first, out ulong second )
	{
		ulong both = Read64( address );
		first = (uint)both;
		second = both >> 32;
	}

	[MethodImpl( AggressiveInlining )]
	public void ReadPair32( ulong address, ulong[] target, int indices )
	{
		ReadPair32( address, out ulong first, out ulong second );
		target[indices >> 8] = second;
		target[indices & 0xFF] = first;
	}

	[MethodImpl( AggressiveInlining )]
	public void WritePair32( ulong address, ulong first, ulong second ) => Write64( address, (uint)first | second << 32 );

	[MethodImpl( AggressiveInlining )]
	public void WritePair32( ulong address, ulong[] source, int indices ) => WritePair32( address, source[indices & 0xFF], source[indices >> 8] );

	[MethodImpl( AggressiveInlining )]
	public void ReadPair64( ulong address, out ulong first, out ulong second )
	{
		int[] map = Map;
		byte[] ram = _low;
		uint page = (uint)(address >> PageBits);
		int offset = (int)address & PageMask;
		if ( page < (uint)map.Length && offset <= PageSize - 16 && (ulong)(uint)(offset += map[page]) + 16 <= (ulong)(uint)ram.Length )
		{
			ReadOnlySpan<byte> bytes = new( ram, offset, 16 );
			first = BitConverter.ToUInt64( bytes );
			second = BitConverter.ToUInt64( bytes.Slice( 8 ) );
			return;
		}

		(first, second) = ReadPairFar( address );
	}

	[MethodImpl( AggressiveInlining )]
	public void ReadPair64( ulong address, ulong[] target, int indices )
	{
		ReadPair64( address, out ulong first, out ulong second );
		target[indices >> 8] = second;
		target[indices & 0xFF] = first;
	}

	[MethodImpl( AggressiveInlining )]
	public void WritePair64( ulong address, ulong first, ulong second )
	{
		int[] map = _writable;
		byte[] ram = _low;
		uint page = (uint)(address >> PageBits);
		int offset = (int)address & PageMask;
		if ( page < (uint)map.Length && offset <= PageSize - 16 && (ulong)(uint)(offset += map[page]) + 16 <= (ulong)(uint)ram.Length )
		{
			Span<byte> bytes = new( ram, offset, 16 );
			BitConverter.TryWriteBytes( bytes, first );
			BitConverter.TryWriteBytes( bytes.Slice( 8 ), second );
			return;
		}

		WritePairFar( address, first, second );
	}

	[MethodImpl( AggressiveInlining )]
	public void WritePair64( ulong address, ulong[] source, int indices ) => WritePair64( address, source[indices & 0xFF], source[indices >> 8] );

	[MethodImpl( NoInlining )]
	private byte ReadFar8( ulong address ) => (byte)ReadFar( address, 1 );

	[MethodImpl( NoInlining )]
	private void WriteFar8( ulong address, byte value ) => WriteFar( address, value, 1 );

	[MethodImpl( NoInlining )]
	private ushort ReadFar16( ulong address ) => (ushort)ReadFar( address, 2 );

	[MethodImpl( NoInlining )]
	private void WriteFar16( ulong address, ushort value ) => WriteFar( address, value, 2 );

	[MethodImpl( NoInlining )]
	private uint ReadFar32( ulong address ) => (uint)ReadFar( address, 4 );

	[MethodImpl( NoInlining )]
	private void WriteFar32( ulong address, uint value ) => WriteFar( address, value, 4 );

	[MethodImpl( NoInlining )]
	private ulong ReadFar64( ulong address ) => ReadFar( address, 8 );

	[MethodImpl( NoInlining )]
	private void WriteFar64( ulong address, ulong value ) => WriteFar( address, value, 8 );

	[MethodImpl( NoInlining )]
	private (ulong First, ulong Second) ReadPairFar( ulong address ) => (ReadFar( address, 8 ), ReadFar( address + 8, 8 ));

	[MethodImpl( NoInlining )]
	private void WritePairFar( ulong address, ulong first, ulong second )
	{
		WriteFar( address, first, 8 );
		WriteFar( address + 8, second, 8 );
	}

	[MethodImpl( NoInlining )]
	private ulong ReadFar( ulong address, int size )
	{
		if ( ((int)address & PageMask) > PageSize - size )
			return ReadSplit( address, size );

		ReadOnlySpan<byte> bytes = GetPages( Translate( address ), size );
		return size switch
		{
			1 => bytes[0],
			2 => BinaryPrimitives.ReadUInt16LittleEndian( bytes ),
			4 => BinaryPrimitives.ReadUInt32LittleEndian( bytes ),
			_ => BinaryPrimitives.ReadUInt64LittleEndian( bytes ),
		};
	}

	[MethodImpl( NoInlining )]
	private void WriteFar( ulong address, ulong value, int size )
	{
		if ( ((int)address & PageMask) > PageSize - size )
		{
			WriteSplit( address, value, size );
			return;
		}

		Span<byte> bytes = GetPages( TranslateWrite( address, size ), size );
		if ( size == 1 )
			bytes[0] = (byte)value;
		else if ( size == 2 )
			BinaryPrimitives.WriteUInt16LittleEndian( bytes, (ushort)value );
		else if ( size == 4 )
			BinaryPrimitives.WriteUInt32LittleEndian( bytes, (uint)value );
		else
			BinaryPrimitives.WriteUInt64LittleEndian( bytes, value );
	}

	[MethodImpl( NoInlining )]
	private ulong ReadSplit( ulong address, int size )
	{
		ulong value = 0;
		for ( int i = 0; i < size; i++ )
			value |= (ulong)GetPages( Translate( address + (ulong)i ), 1 )[0] << (i * 8);
		return value;
	}

	[MethodImpl( NoInlining )]
	private void WriteSplit( ulong address, ulong value, int size )
	{
		TranslateWrite( address + (ulong)size - 1, 1 );
		for ( int i = 0; i < size; i++ )
			GetPages( TranslateWrite( address + (ulong)i, 1 ), 1 )[0] = (byte)(value >> (i * 8));
	}

	public bool TryExchange32( ulong address, uint expected, uint value )
	{
		Monitor.Enter( address );
		bool isExpected = Read32( address ) == expected;
		if ( isExpected )
			Write32( address, value );
		Monitor.Leave( address );
		return isExpected;
	}

	public void Release32( ulong address, uint value )
	{
		Monitor.Enter( address );
		Write32( address, value );
		Monitor.Leave( address );
	}

	public Span<byte> Slice( ulong address, ulong size )
	{
		int offset = Translate( address );
		int length = PageSize - ((int)address & PageMask);
		while ( (ulong)length < size && IsMapped( address + (ulong)length ) && Translate( address + (ulong)length ) == offset + length )
			length += PageSize;
		return GetPages( offset, (int)Math.Min( (ulong)length, size ) );
	}

	public void CopyWords( ulong address, uint[] target, int start, int count )
	{
		int offset = Translate( address );
		Buffer.BlockCopy( offset < 0 ? _high : _low, offset & int.MaxValue, target, start * 4, count * 4 );
	}

	public Span<byte> SliceForWriting( ulong address, ulong size )
	{
		Span<byte> slice = Slice( address, size );
		for ( int at = 0; at < slice.Length; )
		{
			ulong start = address + (ulong)at;
			int count = Math.Min( slice.Length - at, PageSize - ((int)start & PageMask) );
			TranslateWrite( start, count );
			at += count;
		}

		return slice;
	}

	public void Read( ulong address, Span<byte> target )
	{
		while ( target.Length > 0 )
		{
			int offset = Translate( address );
			int count = Math.Min( target.Length, PageSize - ((int)address & PageMask) );
			GetPages( offset, count ).CopyTo( target );
			target = target.Slice( count );
			address += (ulong)count;
		}
	}

	public void Write( ulong address, ReadOnlySpan<byte> source )
	{
		while ( source.Length > 0 )
		{
			int count = Math.Min( source.Length, PageSize - ((int)address & PageMask) );
			int offset = TranslateWrite( address, count );
			source.Slice( 0, count ).CopyTo( GetPages( offset, count ) );
			source = source.Slice( count );
			address += (ulong)count;
		}
	}

	public void Fill( ulong address, ulong size, byte value )
	{
		while ( size > 0 )
		{
			int count = (int)Math.Min( size, (ulong)(PageSize - ((int)address & PageMask)) );
			int offset = TranslateWrite( address, count );
			GetPages( offset, count ).Fill( value );
			size -= (ulong)count;
			address += (ulong)count;
		}
	}
}
