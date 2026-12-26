namespace Emulotl.Switch;

public sealed class GpuChannel
{
	private const int ReportedSpeed = 256;
	private const long TicksPerSecond = 614_400_000 / ReportedSpeed;
	private const int HostMethods = 0x60;
	private const int SemaphoreAddress = 4;
	private const int SemaphorePayload = 6;
	private const int SemaphoreMethod = 7;
	private const int SyncMethod = 0x1D;
	private const int MacroCodePointer = 0x45;
	private const int MacroCode = 0x46;
	private const int MacroStartPointer = 0x47;
	private const int MacroStart = 0x48;
	private const int ShadowControl = 0x49;
	private const uint ReleaseOperation = 2;
	private const uint ShortRelease = 1 << 24;
	private const int InstanceCountArgument = 2;

	private readonly MacroProcessor _macros = new();
	private readonly uint[] _host = new uint[HostMethods];
	private readonly GpuEngine[] _engines;
	private readonly Engine3D _graphics;
	private uint[] _words = new uint[0x4000];
	private int _method;
	private int _subchannel;
	private int _remaining;
	private bool _isFixed;
	private bool _isFixedAfterFirst;

	public GpuMemory Memory { get; set; }
	public IGpuRenderer Renderer { get; }
	public long Time { get; set; }
	public List<uint> Reached { get; set; }

	public GpuChannel( IGpuRenderer renderer )
	{
		Renderer = renderer;
		_graphics = new Engine3D( this );
		_engines = [_graphics, new ComputeEngine( this ), new InlineEngine( this ), new BlitEngine( this ), new CopyEngine( this ), null, null, null];
	}

	public void WriteReport( ulong address, ulong value )
	{
		Memory.Write64( address, value );
		Memory.Write64( address + 8, (ulong)(Time / (Kernel.CyclesPerSecond / TicksPerSecond)) );
	}

	public void WriteRow( ulong address, in BlockLayout layout, int x, int y, int z, ReadOnlySpan<byte> row )
	{
		if ( layout.IsLinear )
		{
			Memory.Write( address + (ulong)layout.GetOffset( x, y, z ), row );
			return;
		}

		while ( row.Length > 0 )
		{
			int count = Math.Min( 16 - (x & 15), row.Length );
			Memory.Write( address + (ulong)layout.GetOffset( x, y, z ), row[..count] );
			row = row[count..];
			x += count;
		}
	}

	public void ReadRow( ulong address, in BlockLayout layout, int x, int y, int z, Span<byte> row )
	{
		if ( layout.IsLinear )
		{
			Memory.Read( address + (ulong)layout.GetOffset( x, y, z ), row );
			return;
		}

		while ( row.Length > 0 )
		{
			int count = Math.Min( 16 - (x & 15), row.Length );
			Memory.Read( address + (ulong)layout.GetOffset( x, y, z ), row[..count] );
			row = row[count..];
			x += count;
		}
	}

	public static int GetLength( ulong entry ) => (int)(entry >> 42 & 0x1FFFFF);

	public void Submit( ulong entry )
	{
		ulong address = entry & 0xFF_FFFF_FFFC;
		int length = GetLength( entry );
		if ( _words.Length < length )
			_words = new uint[length];

		Memory.ReadWords( address, _words, 0, length );
		Process( _words.AsSpan( 0, length ), address );
	}

	public void AdvancePoint( uint id )
	{
		_graphics.Flush();
		if ( (id & 0xFFF) < SyncPoints.Count )
			Reached.Add( id & 0xFFF );
	}

	public void Finish() => _graphics.Flush();

	private void Process( ReadOnlySpan<uint> words, ulong address )
	{
		int at = 0;
		while ( at < words.Length )
		{
			if ( _remaining == 0 )
			{
				Start( words[at], address + (ulong)at * sizeof( uint ) );
				at++;
				continue;
			}

			if ( _isFixed && _method >= HostMethods && _method < GpuEngine.MethodCount )
			{
				int count = Math.Min( _remaining, words.Length - at );
				_engines[_subchannel]?.WriteMany( _method, words.Slice( at, count ) );
				_remaining -= count;
				at += count;
				continue;
			}

			_remaining--;
			Send( _method, words[at], _remaining == 0, address + (ulong)at * sizeof( uint ) );
			at++;
			if ( !_isFixed )
				_method++;
			_isFixed |= _isFixedAfterFirst;
		}
	}

	private void Start( uint word, ulong address )
	{
		uint operation = word >> 29;
		_method = (int)(word & 0xFFF);
		_subchannel = (int)(word >> 13 & 7);
		uint count = word >> 16 & 0x1FFF;
		if ( operation == 4 )
		{
			Send( _method, count, true, address );
			return;
		}

		if ( operation is not (1 or 3 or 5) )
			return;

		_remaining = (int)count;
		_isFixed = operation == 3;
		_isFixedAfterFirst = operation == 5;
	}

	private void Send( int method, uint value, bool isLast, ulong address )
	{
		if ( method < HostMethods )
			WriteHost( method, value );
		else if ( method < GpuEngine.MethodCount )
			_engines[_subchannel]?.Write( method, value );
		else
			CallMacro( method, value, isLast, address );
	}

	private void CallMacro( int method, uint value, bool isLast, ulong address )
	{
		if ( _engines[_subchannel] is not { } engine )
			return;

		if ( (method & 1) != 0 )
			_macros.Push( value, address );
		else
			_macros.Begin( value, address );
		if ( !isLast )
			return;

		int index = method >> 1 & 0x7F;
		if ( _macros.IsIndirectDraw( index ) )
			_graphics.CountAddress = FindWrittenCount();
		_macros.Run( index, engine );
		_graphics.Flush();
		_graphics.CountAddress = 0;
	}

	private ulong FindWrittenCount()
	{
		ulong address = _macros.GetAddress( InstanceCountArgument );
		if ( address == 0 || !Renderer.IsWritten( address, sizeof( uint ) ) )
			return 0;

		_macros.Replace( InstanceCountArgument, 1 );
		return address;
	}

	private void WriteHost( int method, uint value )
	{
		_host[method] = value;
		switch ( method )
		{
			case SemaphoreMethod:
				Signal( value );
				break;
			case SyncMethod:
				if ( (value & 1) != 0 )
					AdvancePoint( value >> 8 );
				break;
			case MacroCodePointer:
				_macros.SetCodePointer( value );
				break;
			case MacroCode:
				_macros.LoadCode( value );
				break;
			case MacroStartPointer:
				_macros.SetStartPointer( value );
				break;
			case MacroStart:
				_macros.LoadStart( value );
				break;
			case ShadowControl:
				_graphics.Registers[ShadowControl] = value;
				break;
		}
	}

	private void Signal( uint value )
	{
		if ( (value & 31) != ReleaseOperation )
			return;

		_graphics.Flush();
		ulong address = (ulong)(_host[SemaphoreAddress] & 0xFF) << 32 | _host[SemaphoreAddress + 1] & ~3u;
		if ( (value & ShortRelease) != 0 )
			Memory.Write32( address, _host[SemaphorePayload] );
		else
			WriteReport( address, _host[SemaphorePayload] );
	}
}
