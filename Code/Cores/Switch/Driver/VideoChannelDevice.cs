namespace Emulotl.Switch;

public sealed class VideoChannelDevice : DriverDevice
{
	private const uint ModulePoints = 16;
	private const int SubmitHeader = 16;
	private const int CommandSize = 12;
	private const int RelocationSize = 16;
	private const int IncrementSize = 20;
	private const int MapHeader = 12;
	private const int MapEntry = 8;
	private const ulong FirstAddress = GuestMemory.PageSize;
	private const ulong LastAddress = 1UL << 32;
	private const long CyclesPerSubmission = 1_900_000;
	private const long CyclesPerCheck = 100_000;
	private const long LongestDelay = Kernel.CyclesPerFrame;

	private readonly Kernel _kernel;
	private readonly Driver _driver;
	private readonly string _path;
	private readonly QueuedSpace _space;
	private readonly Host1x _processor;
	private readonly SortedList<ulong, (uint Handle, ulong Size)> _mappings = new();
	private readonly Stack<VideoSubmission> _unused = new();
	private readonly List<ulong> _pinned = new();
	private long _busyUntil;

	public VideoChannelDevice( Kernel kernel, Driver driver, string path )
	{
		_kernel = kernel;
		_driver = driver;
		_path = path;
		GpuMemory memory = new( kernel.Memory );
		_space = new QueuedSpace( memory, driver.VideoQueue );
		_processor = new Host1x( new Nvdec( memory ), new Vic( memory ) );
	}

	public override uint Control( uint request, Span<byte> data, ReadOnlySpan<byte> input, Span<byte> output )
	{
		switch ( request & 0xFFFF )
		{
			case 0x4801:
			case 0x4803:
			case 0x0007:
				return DriverResult.Success;
			case 0x0001:
				return Submit( data );
			case 0x0002:
				if ( Read( data, 0 ) >= ModulePoints )
					return DriverResult.BadParameter;
				Write( data, 4, _driver.Points.GetModulePoint( _path, Read( data, 0 ) ) );
				return DriverResult.Success;
			case 0x0003:
				Write( data, 4, 0 );
				return DriverResult.Success;
			case 0x0009:
				return Map( data );
			case 0x000A:
				return Unmap( data );
			default:
				return Unsupported( request );
		}
	}

	private uint Submit( Span<byte> data )
	{
		int relocationCount = (int)Read( data, 4 );
		int relocations = SubmitHeader + (int)Read( data, 0 ) * CommandSize;
		int increments = relocations + relocationCount * (RelocationSize + sizeof( uint ));
		VideoSubmission submission = TakeSubmission();
		bool isValid = Relocate( data[relocations..increments], relocationCount ) && ReadCommands( data[SubmitHeader..relocations], submission );
		if ( isValid )
		{
			ReserveFences( data[increments..], (int)Read( data, 8 ), (int)Read( data, 12 ) );
			Start( submission );
		}
		else
		{
			_unused.Push( submission );
		}

		foreach ( ulong address in _pinned )
			Unmap( address );
		_pinned.Clear();
		return isValid ? DriverResult.Success : DriverResult.BadParameter;
	}

	private VideoSubmission TakeSubmission()
	{
		if ( !_unused.TryPop( out VideoSubmission submission ) )
			return new VideoSubmission( _processor, Finish );

		submission.Clear();
		return submission;
	}

	private bool Relocate( ReadOnlySpan<byte> data, int count )
	{
		ReadOnlySpan<byte> shifts = data[(count * RelocationSize)..];
		for ( int i = 0; i < count; i++ )
		{
			ReadOnlySpan<byte> relocation = data.Slice( i * RelocationSize, RelocationSize );
			if ( _driver.Maps.Get( Read( relocation, 0 ) ) is not { } commands || _driver.Maps.Get( Read( relocation, 8 ) ) is not { } target )
				return false;

			ulong address = FindAddress( target.Handle );
			if ( address == 0 )
			{
				address = Map( target );
				if ( address == 0 )
					return false;
				_pinned.Add( address );
			}

			ulong value = address + Read( relocation, 12 ) >> (int)Read( shifts, i * sizeof( uint ) );
			_kernel.Memory.Write32( commands.Address + Read( relocation, 4 ), (uint)value );
		}

		return true;
	}

	private bool ReadCommands( ReadOnlySpan<byte> data, VideoSubmission submission )
	{
		for ( ; !data.IsEmpty; data = data[CommandSize..] )
		{
			if ( _driver.Maps.Get( Read( data, 0 ) ) is not { } map )
				return false;

			_kernel.Memory.Read( map.Address + Read( data, 4 ), submission.Add( (int)Read( data, 8 ) * sizeof( uint ) ) );
		}

		return true;
	}

	private void ReserveFences( Span<byte> data, int incrementCount, int fenceCount )
	{
		Span<byte> fences = data[(incrementCount * IncrementSize)..];
		for ( int i = 0; i < incrementCount; i++ )
		{
			ReadOnlySpan<byte> increment = data.Slice( i * IncrementSize, IncrementSize );
			uint threshold = _driver.Points.Reserve( Read( increment, 0 ), Read( increment, 4 ) );
			if ( i < fenceCount )
				Write( fences, i * sizeof( uint ), threshold );
		}
	}

	private void Start( VideoSubmission submission )
	{
		_driver.VideoQueue.Enqueue( submission.Job );
		_busyUntil = Math.Max( _busyUntil, _kernel.Time ) + CyclesPerSubmission;
		submission.Deadline = _busyUntil + LongestDelay;
		_kernel.Schedule( submission.Fence, _busyUntil - _kernel.Time );
	}

	private void Finish( VideoSubmission submission )
	{
		if ( !submission.Job.IsDone && _kernel.Time < submission.Deadline )
		{
			_kernel.Schedule( submission.Fence, CyclesPerCheck );
			return;
		}

		_driver.VideoQueue.Wait( submission.Job );
		foreach ( uint point in submission.Reached )
			_driver.Points.Increment( point );
		_unused.Push( submission );
	}

	private uint Map( Span<byte> data )
	{
		for ( Span<byte> entry = data[MapHeader..]; entry.Length >= MapEntry; entry = entry[MapEntry..] )
		{
			uint handle = Read( entry, 0 );
			if ( handle == 0 )
				continue;
			if ( _driver.Maps.Get( handle ) is not { } map )
				return DriverResult.BadParameter;

			ulong address = FindAddress( handle );
			if ( address == 0 )
				address = Map( map );
			if ( address == 0 )
				return DriverResult.BadParameter;

			Write( entry, 4, (uint)address );
		}

		return DriverResult.Success;
	}

	private uint Unmap( Span<byte> data )
	{
		for ( Span<byte> entry = data[MapHeader..]; entry.Length >= MapEntry; entry = entry[MapEntry..] )
		{
			ulong address = FindAddress( Read( entry, 0 ) );
			if ( address != 0 )
				Unmap( address );
		}

		return DriverResult.Success;
	}

	private ulong Map( MemoryMap map )
	{
		ulong address = FindFree( map.Size );
		if ( address == 0 )
			return 0;

		_space.Map( address, map.Address, map.Size, 0 );
		_mappings[address] = (map.Handle, map.Size);
		return address;
	}

	private void Unmap( ulong address )
	{
		_space.Unmap( address, _mappings[address].Size );
		_mappings.Remove( address );
	}

	private ulong FindAddress( uint handle )
	{
		foreach ( (ulong address, (uint Handle, ulong Size) mapping) in _mappings )
		{
			if ( mapping.Handle == handle )
				return address;
		}

		return 0;
	}

	private ulong FindFree( ulong size )
	{
		ulong address = FirstAddress;
		foreach ( (ulong start, (uint Handle, ulong Size) mapping) in _mappings )
		{
			if ( address + size <= start )
				break;
			address = start + mapping.Size;
		}

		return address + size <= LastAddress ? address : 0;
	}
}
