using System.Text;

namespace Emulotl.Switch;

public sealed partial class Kernel
{
	public const uint CurrentThread = 0xFFFF8000;
	public const uint CurrentProcess = 0xFFFF8001;

	private const int NameLength = 12;

	[SkipHotload]
	private static int[] _supportedCalls =
	[
		0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09, 0x0A, 0x0B, 0x0C, 0x0D, 0x0E, 0x0F, 0x10,
		0x11, 0x12, 0x13, 0x14, 0x15, 0x16, 0x17, 0x18, 0x19, 0x1A, 0x1B, 0x1C, 0x1D, 0x1E, 0x1F, 0x21,
		0x22, 0x24, 0x25, 0x26, 0x27, 0x28, 0x29, 0x2C, 0x2D, 0x32, 0x33, 0x34, 0x35, 0x45, 0x4B, 0x4C,
		0x51, 0x52, 0x73, 0x77, 0x78,
	];

	private readonly IpcCall _call;

	public static ulong SupportedCalls( int first )
	{
		ulong mask = 0;
		foreach ( int number in _supportedCalls )
		{
			if ( number >> 6 == first >> 6 )
				mask |= 1UL << (number & 63);
		}

		return mask;
	}

	private void Call( GuestThread thread, int number )
	{
		ulong[] x = thread.Cpu.X;
		switch ( number )
		{
			case 0x07:
				HasExited = true;
				return;
			case 0x0A:
				ExitThread( thread );
				return;
			case 0x0B:
				Sleep( thread, (long)x[0] );
				return;
			case 0x10:
				x[0] = (ulong)thread.Core;
				return;
			case 0x1D:
				SignalCondition( x[0], (int)x[1] );
				return;
			case 0x1E:
				x[0] = Ticks;
				return;
			case 0x28:
				return;
		}

		uint result = Dispatch( thread, number, x );
		if ( !thread.IsRestarting )
			x[0] = result;
	}

	private uint Dispatch( GuestThread thread, int number, ulong[] x )
	{
		uint error;
		switch ( number )
		{
			case 0x01:
				return Space.SetHeapSize( x[1], out x[1] );
			case 0x02:
				return CheckRange( x[0], x[1], out error ) && CheckPermission( x[2], out error ) ? Space.SetPermission( x[0], x[1], (MemoryPermission)x[2] ) : error;
			case 0x03:
				return CheckRange( x[0], x[1], out error ) ? Space.SetAttributes( x[0], x[1], (MemoryAttributes)x[2], (MemoryAttributes)x[3] ) : error;
			case 0x04:
				return CheckRange( x[0], x[2], out error ) ? Space.MapStack( x[0], x[1], x[2] ) : error;
			case 0x05:
				return CheckRange( x[0], x[2], out error ) ? Space.UnmapStack( x[0], x[1], x[2] ) : error;
			case 0x06:
				return QueryMemory( x );
			case 0x08:
				return CreateThread( x );
			case 0x09:
				return StartThread( (uint)x[0] );
			case 0x0C:
				return GetPriority( thread, x );
			case 0x0D:
				return SetPriority( GetObject<GuestThread>( thread, (uint)x[0] ), (int)x[1] );
			case 0x0E:
				return GetCoreMask( GetObject<GuestThread>( thread, (uint)x[2] ), x );
			case 0x0F:
				return SetCoreMask( GetObject<GuestThread>( thread, (uint)x[0] ), (int)x[1], x[2] );
			case 0x11:
				return SignalEvent( (uint)x[0] );
			case 0x12:
				return ClearEvent( (uint)x[0] );
			case 0x13:
				return MapSharedMemory( (uint)x[0], x[1], x[2], (MemoryPermission)x[3] );
			case 0x14:
				return CheckRange( x[1], x[2], out error ) ? Space.UnmapShared( x[1], x[2], MemoryKind.Shared ) : error;
			case 0x15:
				return CreateTransferMemory( x );
			case 0x16:
				return Handles.Close( (uint)x[0] ) ? KernelResult.Success : KernelResult.InvalidHandle;
			case 0x17:
				return ResetSignal( (uint)x[0] );
			case 0x18:
				return WaitSynchronization( thread, x[1], (int)x[2], (long)x[3] );
			case 0x19:
				return CancelSynchronization( (uint)x[0] );
			case 0x1A:
				return LockMutex( thread, (uint)x[0], x[1], (uint)x[2] );
			case 0x1B:
				return UnlockMutex( thread, x[0] );
			case 0x1C:
				return WaitCondition( thread, x[0], x[1], (uint)x[2], (long)x[3] );
			case 0x1F:
				return ConnectToNamedPort( x );
			case 0x21:
				return SendRequest( thread, thread.Cpu.TlsAddress, IpcCall.MessageSize, (uint)x[0] );
			case 0x22:
				return SendRequest( thread, x[0], (int)x[1], (uint)x[2] );
			case 0x24:
				x[1] = ProcessId;
				return KernelResult.Success;
			case 0x25:
				return GetThreadId( thread, x );
			case 0x26:
				return Break( thread, x[0], x[1], x[2] );
			case 0x27:
				return KernelResult.Success;
			case 0x29:
				return GetInfo( thread, x );
			case 0x2C:
				return CheckPhysicalRange( x[0], x[1], out error ) ? Space.MapPhysical( x[0], x[1] ) : error;
			case 0x2D:
				return CheckPhysicalRange( x[0], x[1], out error ) ? Space.UnmapPhysical( x[0], x[1] ) : error;
			case 0x32:
				return SetActivity( thread, (uint)x[0], (uint)x[1] );
			case 0x33:
				return GetContext( thread, x[0], (uint)x[1] );
			case 0x34:
				return WaitForAddress( thread, x[0], (uint)x[1], (int)x[2], (long)x[3] );
			case 0x35:
				return SignalToAddress( x[0], (uint)x[1], (int)x[2], (int)x[3] );
			case 0x45:
				return CreateEvent( x );
			case 0x4B:
				return CreateCodeMemory( x );
			case 0x4C:
				return ControlCodeMemory( (uint)x[0], (uint)x[1], x[2], x[3], (MemoryPermission)x[4] );
			case 0x51:
				return MapTransferMemory( (uint)x[0], x[1], x[2], (MemoryPermission)x[3] );
			case 0x52:
				return CheckRange( x[1], x[2], out error ) ? UnmapTransferMemory( x[1], x[2] ) : error;
			case 0x73:
				return CheckRange( x[1], x[2], out error ) ? Space.SetProcessPermission( x[1], x[2], (MemoryPermission)x[3] ) : error;
			case 0x77:
				return CheckRange( x[1], x[3], out error ) ? Space.MapCode( x[1], x[2], x[3] ) : error;
			case 0x78:
				return CheckRange( x[1], x[3], out error ) ? Space.UnmapCode( x[1], x[2], x[3] ) : error;
			default:
				EmuLog.Write( LogCategory.Core, LogLevel.Stub, $"Supervisor call 0x{number:X2} is not supported" );
				return KernelResult.NotImplemented;
		}
	}

	private T GetObject<T>( GuestThread current, uint handle ) where T : KernelObject => handle switch
	{
		CurrentThread => current as T,
		CurrentProcess => Process as T,
		_ => Handles.Get<T>( handle ),
	};

	private static bool CheckRange( ulong address, ulong size, out uint error )
	{
		if ( (address & GuestMemory.PageMask) != 0 )
			error = KernelResult.InvalidAddress;
		else if ( size == 0 || (size & GuestMemory.PageMask) != 0 )
			error = KernelResult.InvalidSize;
		else
			error = KernelResult.Success;
		return error == KernelResult.Success;
	}

	private bool CheckPhysicalRange( ulong address, ulong size, out uint error )
	{
		if ( CheckRange( address, size, out error ) && Space.SystemResourceSize == 0 )
			error = KernelResult.InvalidState;
		return error == KernelResult.Success;
	}

	private static bool CheckPermission( ulong permission, out uint error )
	{
		error = (uint)permission is 0 or 1 or 3 ? KernelResult.Success : KernelResult.InvalidPermission;
		return error == KernelResult.Success;
	}

	private uint AddHandle( KernelObject value, ulong[] x, int register )
	{
		uint handle = Handles.Add( value );
		x[register] = handle;
		return handle == 0 ? KernelResult.HandleTableFull : KernelResult.Success;
	}

	private void Sleep( GuestThread thread, long nanoseconds )
	{
		if ( nanoseconds > 0 )
		{
			Suspend( thread, nanoseconds );
			return;
		}

		Rotate( thread.Core, thread.Priority );
	}

	private uint QueryMemory( ulong[] x )
	{
		MemoryBlock block = Space.Query( x[2] );
		ulong target = x[0];
		Memory.Write64( target, block.Address );
		Memory.Write64( target + 8, block.Size );
		Memory.Write32( target + 16, (uint)block.Kind );
		Memory.Write32( target + 20, (uint)block.Attributes );
		Memory.Write32( target + 24, (uint)block.Permission );
		Memory.Write32( target + 28, 0 );
		Memory.Write32( target + 32, 0 );
		Memory.Write32( target + 36, 0 );
		x[1] = 0;
		return KernelResult.Success;
	}

	private uint CreateThread( ulong[] x )
	{
		int priority = (int)x[4];
		int core = (int)x[5];
		if ( core == -2 )
			core = 0;
		if ( core is < 0 or >= CoreCount )
			return KernelResult.InvalidCore;
		if ( priority is < 0 or >= PriorityCount )
			return KernelResult.InvalidPriority;

		return AddHandle( CreateThread( x[1], x[2], x[3], priority, core ), x, 1 );
	}

	private uint StartThread( uint handle )
	{
		GuestThread thread = Handles.Get<GuestThread>( handle );
		if ( thread == null )
			return KernelResult.InvalidHandle;
		if ( thread.State != ThreadState.Created )
			return KernelResult.InvalidState;

		StartThread( thread );
		return KernelResult.Success;
	}

	private uint GetPriority( GuestThread current, ulong[] x )
	{
		GuestThread thread = GetObject<GuestThread>( current, (uint)x[1] );
		if ( thread == null )
			return KernelResult.InvalidHandle;

		x[1] = (ulong)thread.BasePriority;
		return KernelResult.Success;
	}

	private uint SetPriority( GuestThread thread, int priority )
	{
		if ( priority is < 0 or >= PriorityCount )
			return KernelResult.InvalidPriority;
		if ( thread == null )
			return KernelResult.InvalidHandle;

		thread.BasePriority = priority;
		UpdatePriority( thread );
		return KernelResult.Success;
	}

	private static uint GetCoreMask( GuestThread thread, ulong[] x )
	{
		if ( thread == null )
			return KernelResult.InvalidHandle;

		x[1] = (uint)thread.IdealCore;
		x[2] = thread.AffinityMask;
		return KernelResult.Success;
	}

	private uint SetCoreMask( GuestThread thread, int core, ulong mask )
	{
		if ( thread == null )
			return KernelResult.InvalidHandle;
		if ( core == -2 )
		{
			core = 0;
			mask = 1;
		}
		else if ( mask == 0 || mask >> CoreCount != 0 )
		{
			return KernelResult.InvalidCore;
		}
		else if ( core == -3 )
		{
			core = thread.IdealCore;
		}
		else if ( core >= CoreCount || core < -1 )
		{
			return KernelResult.InvalidCore;
		}
		else if ( core >= 0 && (mask >> core & 1) == 0 )
		{
			return KernelResult.InvalidCombination;
		}

		thread.IdealCore = core;
		thread.AffinityMask = mask;
		if ( (mask >> thread.Core & 1) == 0 )
			Move( thread, core >= 0 ? core : System.Numerics.BitOperations.TrailingZeroCount( mask ) );
		return KernelResult.Success;
	}

	private uint CreateEvent( ulong[] x )
	{
		KernelEvent created = new( this );
		uint result = AddHandle( created.Writable, x, 1 );
		return result == KernelResult.Success ? AddHandle( created, x, 2 ) : result;
	}

	private uint SignalEvent( uint handle )
	{
		if ( Handles.Get<WritableEvent>( handle ) is not { } writable )
			return KernelResult.InvalidHandle;

		writable.Readable.Signal();
		return KernelResult.Success;
	}

	private uint ClearEvent( uint handle )
	{
		KernelEvent readable = Handles.Get<KernelEvent>( handle ) ?? Handles.Get<WritableEvent>( handle )?.Readable;
		if ( readable == null )
			return KernelResult.InvalidHandle;

		readable.Clear();
		return KernelResult.Success;
	}

	private uint ResetSignal( uint handle )
	{
		if ( Handles.Get<KernelEvent>( handle ) is not { } readable )
			return KernelResult.InvalidHandle;
		if ( !readable.IsSignaled )
			return KernelResult.InvalidState;

		readable.Clear();
		return KernelResult.Success;
	}

	private uint MapSharedMemory( uint handle, ulong address, ulong size, MemoryPermission permission )
	{
		if ( Handles.Get<SharedMemory>( handle ) is not { } shared )
			return KernelResult.InvalidHandle;

		if ( !CheckRange( address, size, out uint error ) )
			return error;

		return (ulong)shared.Runs[0].Count << GuestMemory.PageBits == size
			? Space.MapShared( address, shared.Runs, MemoryKind.Shared, permission )
			: KernelResult.InvalidSize;
	}

	private uint CreateTransferMemory( ulong[] x )
	{
		TransferMemory transfer = new( Space, x[1], x[2] );
		uint result = CheckRange( x[1], x[2], out uint error ) && CheckPermission( x[3], out error ) ? Space.Borrow( x[1], x[2], (MemoryPermission)x[3], transfer.Runs ) : error;
		return result == KernelResult.Success ? AddHandle( transfer, x, 1 ) : result;
	}

	private uint MapTransferMemory( uint handle, ulong address, ulong size, MemoryPermission permission )
	{
		if ( Handles.Get<TransferMemory>( handle ) is not { } transfer )
			return KernelResult.InvalidHandle;
		if ( transfer.Size != size )
			return KernelResult.InvalidSize;

		MemoryKind kind = permission == MemoryPermission.None ? MemoryKind.TransferIsolated : MemoryKind.Transfer;
		return CheckRange( address, size, out uint error ) ? Space.MapShared( address, transfer.Runs, kind, MemoryPermission.ReadWrite ) : error;
	}

	private uint UnmapTransferMemory( ulong address, ulong size )
	{
		MemoryKind kind = Space.Query( address ).Kind;
		return kind is MemoryKind.Transfer or MemoryKind.TransferIsolated ? Space.UnmapShared( address, size, kind ) : KernelResult.InvalidMemoryState;
	}

	private uint CreateCodeMemory( ulong[] x )
	{
		CodeMemory code = new( Space, x[1], x[2] );
		uint result = CheckRange( x[1], x[2], out uint error ) ? Space.Borrow( x[1], x[2], MemoryPermission.None, code.Runs ) : error;
		return result == KernelResult.Success ? AddHandle( code, x, 1 ) : result;
	}

	private uint ControlCodeMemory( uint handle, uint operation, ulong address, ulong size, MemoryPermission permission )
	{
		if ( Handles.Get<CodeMemory>( handle ) is not { } code )
			return KernelResult.InvalidHandle;
		if ( code.Size != size )
			return KernelResult.InvalidSize;

		if ( !CheckRange( address, size, out uint error ) )
			return error;

		return operation switch
		{
			0 => Space.MapShared( address, code.Runs, MemoryKind.CodeWritable, MemoryPermission.ReadWrite ),
			1 => Space.MapShared( address, code.Runs, MemoryKind.CodeReadOnly, permission ),
			2 => Space.UnmapShared( address, size, MemoryKind.CodeWritable ),
			3 => Space.UnmapShared( address, size, MemoryKind.CodeReadOnly ),
			_ => KernelResult.InvalidEnum,
		};
	}

	private uint ConnectToNamedPort( ulong[] x )
	{
		Span<byte> name = stackalloc byte[NameLength];
		Memory.Read( x[1], name );
		int length = name.IndexOf( (byte)0 );
		if ( length < 0 )
			return KernelResult.OutOfRange;

		Service service = ConnectPort?.Invoke( Encoding.ASCII.GetString( name[..length] ) );
		return service == null ? KernelResult.NotFound : AddHandle( new Session( service ), x, 1 );
	}

	private uint SendRequest( GuestThread thread, ulong address, int size, uint handle )
	{
		if ( Handles.Get<Session>( handle ) is not { } session )
			return KernelResult.InvalidHandle;

		return _call.Run( thread, session, address, size );
	}

	private uint GetThreadId( GuestThread current, ulong[] x )
	{
		GuestThread thread = GetObject<GuestThread>( current, (uint)x[1] );
		if ( thread == null )
			return KernelResult.InvalidHandle;

		x[1] = thread.Id;
		return KernelResult.Success;
	}

	private uint Break( GuestThread thread, ulong reason, ulong info, ulong size )
	{
		if ( (reason & 0x80000000) != 0 )
			return KernelResult.Success;

		ulong value = size switch
		{
			4 when Memory.IsMapped( info ) => Memory.Read32( info ),
			8 when Memory.IsMapped( info ) => Memory.Read64( info ),
			_ => info,
		};

		throw new GuestFault( $"The program stopped itself with reason {reason}, value 0x{value:X}", thread.Cpu.X[30] );
	}

	private uint GetInfo( GuestThread current, ulong[] x )
	{
		uint type = (uint)x[1];
		uint handle = (uint)x[2];
		ulong detail = x[3];
		switch ( type )
		{
			case 8:
			case 9:
				x[1] = 0;
				return handle == 0 ? KernelResult.Success : KernelResult.InvalidHandle;
			case 10:
				x[1] = 0;
				return KernelResult.Success;
			case 11:
				if ( detail > 3 )
					return KernelResult.InvalidCombination;
				x[1] = _entropy[detail];
				return KernelResult.Success;
			case 25:
				if ( GetObject<GuestThread>( current, handle ) is not { } thread )
					return KernelResult.InvalidHandle;
				x[1] = ToTicks( thread.RunningTime );
				return KernelResult.Success;
		}

		if ( GetObject<ProcessObject>( current, handle ) == null )
			return KernelResult.InvalidHandle;

		ulong? value = type switch
		{
			0 => 0xF,
			1 => ulong.MaxValue,
			2 => AddressSpace.AliasStart,
			3 => Space.AliasSize,
			4 => AddressSpace.HeapStart,
			5 => AddressSpace.HeapSize,
			6 => Space.TotalSize,
			7 => Space.UsedSize,
			12 => AddressSpace.Start,
			13 => AddressSpace.End - AddressSpace.Start,
			14 => AddressSpace.Start,
			15 => AddressSpace.CodeEnd - AddressSpace.Start,
			16 => Space.SystemResourceSize,
			17 => 0,
			18 => ProgramId,
			20 => _processLocal,
			21 => Space.TotalSize - Space.SystemResourceSize,
			22 => Space.UsedSize - Space.SystemResourceSize,
			28 => 0,
			23 => 1,
			24 => (ulong)Math.Max( ThreadLimit - Threads.Count, 0 ),
			_ => null,
		};

		if ( value is not { } known )
			return KernelResult.InvalidEnum;

		x[1] = known;
		return KernelResult.Success;
	}

	private uint SetActivity( GuestThread current, uint handle, uint activity )
	{
		if ( activity > 1 )
			return KernelResult.InvalidEnum;
		if ( Handles.Get<GuestThread>( handle ) is not { } thread )
			return KernelResult.InvalidHandle;
		if ( thread == current )
			return KernelResult.Busy;

		bool isPaused = activity == 1;
		if ( thread.IsPaused == isPaused )
			return KernelResult.InvalidState;

		if ( thread.Lane is { } lane )
			Recall( lane );
		Dequeue( thread );
		thread.IsPaused = isPaused;
		Enqueue( thread );
		return KernelResult.Success;
	}

	private uint GetContext( GuestThread current, ulong address, uint handle )
	{
		if ( Handles.Get<GuestThread>( handle ) is not { } thread )
			return KernelResult.InvalidHandle;
		if ( thread == current || !thread.IsPaused )
			return KernelResult.InvalidState;

		ArmThread cpu = thread.Cpu;
		for ( int i = 0; i < 31; i++ )
			Memory.Write64( address + (ulong)i * 8, cpu.X[i] );
		Memory.Write64( address + 0xF8, cpu.X[ArmThread.SP] );
		Memory.Write64( address + 0x100, cpu.PC );
		Memory.Write64( address + 0x108, cpu.Nzcv );
		for ( int i = 0; i < ArmThread.VectorWords; i++ )
			Memory.Write64( address + 0x110 + (ulong)i * 8, cpu.V[i] );
		Memory.Write32( address + 0x310, cpu.Fpcr );
		Memory.Write32( address + 0x314, cpu.Fpsr );
		Memory.Write64( address + 0x318, cpu.TpidrEl0 );
		return KernelResult.Success;
	}
}
