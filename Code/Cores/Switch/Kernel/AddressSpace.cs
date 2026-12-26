namespace Emulotl.Switch;

public sealed class AddressSpace
{
	public const int AddressBits = 36;
	public const ulong Start = 0x8000000;
	public const ulong End = 1UL << AddressBits;
	public const ulong CodeEnd = 0x80000000;
	public const ulong HeapStart = CodeEnd;
	public const ulong HeapSize = 0x180000000;
	public const ulong AliasStart = HeapStart + HeapSize;

	private const ulong NarrowAliasSize = 0x180000000;
	private const ulong WideAliasSize = 0x800000000;
	private const ulong HeapAlignment = 0x200000;
	public const long SystemSize = 0x2000000;
	public const long ApplicationSize = 0xCD500000;

	private const int SystemPageCount = (int)(SystemSize >> GuestMemory.PageBits);

	private readonly GuestMemory _memory;
	private readonly List<MemoryBlock> _blocks = new();
	private ulong _heapSize;

	public PageAllocator Pages { get; }
	public PageAllocator SystemPages { get; }
	public Action CodeChanged { get; set; }
	public ulong TotalSize => ApplicationSize;
	public ulong UsedSize { get; private set; }
	public ulong AliasSize { get; private set; } = NarrowAliasSize;
	public ulong SystemResourceSize { get; private set; }

	public AddressSpace( GuestMemory memory )
	{
		_memory = memory;
		SystemPages = new PageAllocator( memory, new PageRun( 0, SystemPageCount ) );
		PageRun low = new( SystemPageCount, memory.LowPages - SystemPageCount );
		PageRun high = new( (int)(GuestMemory.HighStart >> GuestMemory.PageBits), memory.HighPages );
		Pages = new PageAllocator( memory, low, high );
		memory.Pages = Pages;
		_blocks.Add( new MemoryBlock { Address = 0, Size = End } );
	}

	public void Configure( ProgramMeta meta )
	{
		AliasSize = meta.HasWideAddressSpace ? WideAliasSize : NarrowAliasSize;
		SystemResourceSize = meta.SystemResourceSize;
		UsedSize += SystemResourceSize;
	}

	public MemoryBlock Query( ulong address )
		=> address < End ? _blocks[Find( address )] : new MemoryBlock { Address = End, Size = ulong.MaxValue - End + 1, Kind = MemoryKind.Reserved };

	public ulong FindUnmapped( ulong start, ulong end, ulong size )
	{
		for ( int i = Find( start ); i < _blocks.Count && _blocks[i].Address < end; i++ )
		{
			if ( _blocks[i].Kind != MemoryKind.Unmapped )
				continue;

			ulong address = Math.Max( start, _blocks[i].Address + (_blocks[i].Address > start ? GuestMemory.PageSize : 0UL) );
			if ( address + size + GuestMemory.PageSize <= Math.Min( end, _blocks[i].End ) )
				return address;
		}

		return 0;
	}

	public uint SetHeapSize( ulong size, out ulong address )
	{
		address = HeapStart;
		if ( (size & (HeapAlignment - 1)) != 0 )
			return KernelResult.InvalidSize;
		if ( size > HeapSize )
			return KernelResult.OutOfMemory;

		if ( size > _heapSize )
		{
			uint result = Allocate( HeapStart + _heapSize, size - _heapSize, MemoryKind.Heap, MemoryPermission.ReadWrite );
			if ( result != KernelResult.Success )
				return result;
		}
		else if ( size < _heapSize )
		{
			ulong removed = _heapSize - size;
			if ( !IsUniform( HeapStart + size, removed, out MemoryBlock block ) || block.Kind != MemoryKind.Heap || !block.IsPlain )
				return KernelResult.InvalidMemoryState;

			Release( HeapStart + size, removed );
		}

		_heapSize = size;
		return KernelResult.Success;
	}

	public uint Allocate( ulong address, ulong size, MemoryKind kind, MemoryPermission permission )
	{
		if ( !IsUnmapped( address, size ) )
			return KernelResult.InvalidMemoryState;
		if ( size > TotalSize - UsedSize )
			return KernelResult.OutOfMemory;

		UsedSize += size;
		_memory.PromisePages( address, (int)(size >> GuestMemory.PageBits) );
		Set( address, size, kind, permission, MemoryAttributes.None );
		return KernelResult.Success;
	}

	public void Release( ulong address, ulong size )
	{
		lock ( _memory.MapLock )
			ReleasePages( address, size );
		UsedSize -= size;
		Unmap( address, size );
	}

	private void ReleasePages( ulong address, ulong size )
	{
		int start = -1;
		int count = 0;
		for ( ulong at = address; at < address + size; at += GuestMemory.PageSize )
		{
			int offset = _memory.Map[(int)(at >> GuestMemory.PageBits)];
			if ( !GuestMemory.IsBacked( offset ) )
				continue;

			int page = offset >>> GuestMemory.PageBits;
			if ( count > 0 && start + count == page )
			{
				count++;
				continue;
			}

			if ( count > 0 )
				Pages.Release( new PageRun( start, count ) );
			start = page;
			count = 1;
		}

		if ( count > 0 )
			Pages.Release( new PageRun( start, count ) );
	}

	public uint MapPhysical( ulong address, ulong size )
	{
		ulong end = address + size;
		if ( address < AliasStart || end > AliasStart + AliasSize )
			return KernelResult.InvalidMemoryRange;

		ulong missing = 0;
		for ( ulong at = address; at < end; at = Query( at ).End )
		{
			if ( Query( at ).Kind == MemoryKind.Unmapped )
				missing += Math.Min( Query( at ).End, end ) - at;
		}

		if ( missing > TotalSize - UsedSize )
			return KernelResult.OutOfMemory;

		for ( ulong at = address; at < end; at = Query( at ).End )
		{
			MemoryBlock block = Query( at );
			if ( block.Kind == MemoryKind.Unmapped )
				Allocate( at, Math.Min( block.End, end ) - at, MemoryKind.Heap, MemoryPermission.ReadWrite );
		}

		return KernelResult.Success;
	}

	public uint UnmapPhysical( ulong address, ulong size )
	{
		ulong end = address + size;
		if ( address < AliasStart || end > AliasStart + AliasSize )
			return KernelResult.InvalidMemoryRange;

		for ( ulong at = address; at < end; at = Query( at ).End )
		{
			MemoryBlock block = Query( at );
			if ( block.Kind != MemoryKind.Unmapped && (block.Kind != MemoryKind.Heap || block.Attributes != MemoryAttributes.None) )
				return KernelResult.InvalidMemoryState;
		}

		for ( ulong at = address; at < end; )
		{
			MemoryBlock block = Query( at );
			ulong length = Math.Min( block.End, end ) - at;
			if ( block.Kind == MemoryKind.Heap )
				Release( at, length );
			at += length;
		}

		return KernelResult.Success;
	}

	public uint Reprotect( ulong address, ulong size, MemoryKind kind, MemoryPermission permission )
	{
		if ( !IsUniform( address, size, out MemoryBlock block ) || block.Kind == MemoryKind.Unmapped )
			return KernelResult.InvalidMemoryState;

		Set( address, size, kind, permission, MemoryAttributes.None );
		return KernelResult.Success;
	}

	public uint SetPermission( ulong address, ulong size, MemoryPermission permission )
	{
		if ( !IsUniform( address, size, out MemoryBlock block, MemoryAttributes.DeviceMapped ) || !block.IsData || block.Attributes != MemoryAttributes.None )
			return KernelResult.InvalidMemoryState;

		if ( block.Permission != permission )
			Set( address, size, block.Kind, permission, block.Attributes );
		return KernelResult.Success;
	}

	public uint SetProcessPermission( ulong address, ulong size, MemoryPermission permission )
	{
		if ( !IsUniform( address, size, out MemoryBlock block ) || block.Kind is not (MemoryKind.CodeStatic or MemoryKind.ModuleCodeStatic) || block.Attributes != MemoryAttributes.None )
			return KernelResult.InvalidMemoryState;

		MemoryKind kind = block.Kind;
		if ( (permission & MemoryPermission.Write) != 0 )
			kind = kind == MemoryKind.CodeStatic ? MemoryKind.CodeMutable : MemoryKind.ModuleCodeMutable;
		Set( address, size, kind, permission, MemoryAttributes.None );
		CodeChanged?.Invoke();
		return KernelResult.Success;
	}

	public uint SetAttributes( ulong address, ulong size, MemoryAttributes mask, MemoryAttributes value )
	{
		if ( !IsUniform( address, size, out MemoryBlock block, MemoryAttributes.DeviceMapped | MemoryAttributes.Uncached ) || !block.IsData && block.Kind != MemoryKind.TransferIsolated )
			return KernelResult.InvalidMemoryState;
		if ( (block.Attributes & (MemoryAttributes.Borrowed | MemoryAttributes.IpcMapped)) != 0 )
			return KernelResult.InvalidMemoryState;

		Set( address, size, block.Kind, block.Permission, block.Attributes & ~mask | value & mask );
		return KernelResult.Success;
	}

	public uint MapStack( ulong target, ulong source, ulong size )
	{
		if ( !IsUniform( source, size, out MemoryBlock block ) || !block.IsData || !block.IsPlain || !IsUnmapped( target, size ) )
			return KernelResult.InvalidMemoryState;

		Copy( target, source, size );
		Set( source, size, block.Kind, MemoryPermission.None, MemoryAttributes.Borrowed );
		Set( target, size, MemoryKind.Stack, MemoryPermission.ReadWrite, MemoryAttributes.None );
		return KernelResult.Success;
	}

	public uint UnmapStack( ulong target, ulong source, ulong size )
	{
		if ( !IsUniform( source, size, out MemoryBlock block ) || !block.IsData || block.Permission != MemoryPermission.None || block.Attributes != MemoryAttributes.Borrowed )
			return KernelResult.InvalidMemoryState;
		if ( !IsUniform( target, size, out MemoryBlock stack ) || stack.Kind != MemoryKind.Stack )
			return KernelResult.InvalidMemoryState;

		Unmap( target, size );
		Set( source, size, block.Kind, MemoryPermission.ReadWrite, MemoryAttributes.None );
		return KernelResult.Success;
	}

	public uint MapCode( ulong target, ulong source, ulong size )
	{
		if ( !IsUniform( source, size, out MemoryBlock block ) || block.Kind != MemoryKind.Heap || !block.IsPlain || !IsUnmapped( target, size ) )
			return KernelResult.InvalidMemoryState;

		Copy( target, source, size );
		Set( source, size, block.Kind, MemoryPermission.None, MemoryAttributes.Borrowed );
		Set( target, size, MemoryKind.ModuleCodeStatic, MemoryPermission.None, MemoryAttributes.None );
		return KernelResult.Success;
	}

	public uint UnmapCode( ulong target, ulong source, ulong size )
	{
		if ( !IsUniform( source, size, out MemoryBlock block ) || block.Kind != MemoryKind.Heap || block.Attributes != MemoryAttributes.Borrowed )
			return KernelResult.InvalidMemoryState;

		MemoryKind kind = Query( target ).Kind;
		if ( kind is not (MemoryKind.ModuleCodeStatic or MemoryKind.ModuleCodeMutable) )
			return KernelResult.InvalidMemoryState;

		Unmap( target, size );
		Set( source, size, MemoryKind.Heap, MemoryPermission.ReadWrite, MemoryAttributes.None );
		CodeChanged?.Invoke();
		return KernelResult.Success;
	}

	public uint Borrow( ulong address, ulong size, MemoryPermission permission, List<PageRun> runs )
	{
		if ( !IsUniform( address, size, out MemoryBlock block, MemoryAttributes.DeviceMapped ) || !block.IsData
			|| block.Permission != MemoryPermission.ReadWrite || (block.Attributes & ~MemoryAttributes.DeviceMapped) != 0 )
			return KernelResult.InvalidMemoryState;

		Collect( address, size, runs );
		Set( address, size, block.Kind, permission, block.Attributes | MemoryAttributes.Borrowed );
		return KernelResult.Success;
	}

	public void EndBorrow( ulong address, ulong size )
	{
		if ( IsUniform( address, size, out MemoryBlock block, MemoryAttributes.DeviceMapped ) && (block.Attributes & MemoryAttributes.Borrowed) != 0 )
			Set( address, size, block.Kind, MemoryPermission.ReadWrite, block.Attributes & ~MemoryAttributes.Borrowed );
	}

	public uint MapShared( ulong address, List<PageRun> runs, MemoryKind kind, MemoryPermission permission )
	{
		ulong size = 0;
		foreach ( PageRun run in runs )
			size += (ulong)run.Count << GuestMemory.PageBits;
		if ( !IsUnmapped( address, size ) )
			return KernelResult.InvalidMemoryState;

		Map( address, runs, kind, permission );
		return KernelResult.Success;
	}

	public uint UnmapShared( ulong address, ulong size, MemoryKind kind )
	{
		if ( !IsUniform( address, size, out MemoryBlock block ) || block.Kind != kind )
			return KernelResult.InvalidMemoryState;

		Unmap( address, size );
		if ( (block.Permission & MemoryPermission.Execute) != 0 )
			CodeChanged?.Invoke();
		return KernelResult.Success;
	}

	private void Map( ulong address, List<PageRun> runs, MemoryKind kind, MemoryPermission permission )
	{
		ulong at = address;
		foreach ( PageRun run in runs )
		{
			_memory.MapPages( at, run.Start << GuestMemory.PageBits, run.Count );
			at += (ulong)run.Count << GuestMemory.PageBits;
		}

		Set( address, at - address, kind, permission, MemoryAttributes.None );
	}

	private void Unmap( ulong address, ulong size )
	{
		_memory.UnmapPages( address, (int)(size >> GuestMemory.PageBits) );
		Set( address, size, MemoryKind.Unmapped, MemoryPermission.None, MemoryAttributes.None );
	}

	private void Copy( ulong target, ulong source, ulong size )
	{
		for ( ulong at = 0; at < size; at += GuestMemory.PageSize )
			_memory.MapPages( target + at, _memory.Translate( source + at ), 1 );
	}

	private void Collect( ulong address, ulong size, List<PageRun> runs )
	{
		for ( ulong at = address; at < address + size; at += GuestMemory.PageSize )
		{
			int page = _memory.Translate( at ) >>> GuestMemory.PageBits;
			if ( runs.Count > 0 && runs[^1].Start + runs[^1].Count == page )
				runs[^1] = new PageRun( runs[^1].Start, runs[^1].Count + 1 );
			else
				runs.Add( new PageRun( page, 1 ) );
		}
	}

	private bool IsUnmapped( ulong address, ulong size )
		=> size > 0 && address + size > address && address + size <= End && Query( address ).Kind == MemoryKind.Unmapped && Query( address ).End >= address + size;

	private bool IsUniform( ulong address, ulong size, out MemoryBlock first, MemoryAttributes ignored = MemoryAttributes.None )
	{
		first = Query( address );
		if ( size == 0 || address + size < address || address + size > End )
			return false;

		for ( ulong at = first.End; at < address + size; at = Query( at ).End )
		{
			MemoryBlock block = Query( at );
			if ( block.Kind != first.Kind || block.Permission != first.Permission || (block.Attributes & ~ignored) != (first.Attributes & ~ignored) )
				return false;
		}

		return true;
	}

	private int Find( ulong address )
	{
		int low = 0;
		int high = _blocks.Count - 1;
		while ( low < high )
		{
			int middle = (low + high + 1) / 2;
			if ( _blocks[middle].Address <= address )
				low = middle;
			else
				high = middle - 1;
		}

		return low;
	}

	private void Set( ulong address, ulong size, MemoryKind kind, MemoryPermission permission, MemoryAttributes attributes )
	{
		int first = Split( address );
		int last = Split( address + size );
		_blocks.RemoveRange( first, last - first );
		MemoryBlock block = new() { Address = address, Size = size, Kind = kind, Permission = permission, Attributes = attributes };
		if ( first < _blocks.Count && _blocks[first].Matches( block ) )
		{
			block.Size += _blocks[first].Size;
			_blocks.RemoveAt( first );
		}

		if ( first > 0 && _blocks[first - 1].Matches( block ) )
		{
			block.Size += _blocks[first - 1].Size;
			block.Address = _blocks[first - 1].Address;
			_blocks[first - 1] = block;
		}
		else
		{
			_blocks.Insert( first, block );
		}
	}

	private int Split( ulong address )
	{
		if ( address >= End )
			return _blocks.Count;

		int index = Find( address );
		MemoryBlock block = _blocks[index];
		if ( block.Address == address )
			return index;

		MemoryBlock rest = block;
		rest.Address = address;
		rest.Size = block.End - address;
		block.Size = address - block.Address;
		_blocks[index] = block;
		_blocks.Insert( index + 1, rest );
		return index + 1;
	}
}
