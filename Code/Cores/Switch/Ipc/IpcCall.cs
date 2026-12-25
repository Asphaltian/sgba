using System.Buffers.Binary;
using System.Text;

namespace Emulotl.Switch;

public readonly record struct IpcBuffer( ulong Address, ulong Size );

public sealed class IpcCall
{
	public const int MessageSize = 0x100;

	private const uint InputMagic = 0x49434653;
	private const uint OutputMagic = 0x4F434653;
	private const int HeaderSize = 16;
	private const int BufferSize = 12;
	private const int CloseType = 2;
	private const int RequestType = 4;
	private const int ControlType = 5;
	private const int RequestWithContextType = 6;
	private const int ControlWithContextType = 7;
	private const int SmallCloseType = 15;
	private const int SmallRequestType = 16;
	private const ushort PointerBufferSize = 0x8000;
	private const int InvokeType = 1;
	private const uint TargetNotFound = 11 | 261 << 9;
	private const uint InvalidHeader = 10 | 202 << 9;

	private readonly Kernel _kernel;
	private readonly List<IpcBuffer> _pointers = new();
	private readonly List<IpcBuffer> _sent = new();
	private readonly List<IpcBuffer> _received = new();
	private readonly List<IpcBuffer> _receiveList = new();
	private readonly List<uint> _handles = new();
	private readonly List<uint> _objects = new();
	private readonly List<KernelObject> _copied = new();
	private readonly List<KernelObject> _moved = new();
	private readonly List<Service> _services = new();
	private readonly byte[] _output = new byte[MessageSize];
	private byte[] _input = new byte[MessageSize];
	private byte[] _scratch = new byte[MessageSize];
	private int _outputSize;
	private int _dataStart;
	private int _cursor;
	private bool _isBlocked;

	public GuestThread Thread { get; private set; }
	public Session Session { get; private set; }
	public uint Command { get; private set; }
	public ulong SenderId { get; private set; }

	public Kernel Kernel => _kernel;
	public GuestMemory Memory => _kernel.Memory;

	public IpcCall( Kernel kernel )
	{
		_kernel = kernel;
	}

	public uint Run( GuestThread thread, Session session, ulong address, int size )
	{
		Thread = thread;
		Session = session;
		if ( _input.Length < size )
			_input = new byte[size];
		Memory.Read( address, _input.AsSpan( 0, size ) );

		int type = Parse();
		_outputSize = 0;
		_isBlocked = false;
		_copied.Clear();
		_moved.Clear();
		_services.Clear();
		switch ( type )
		{
			case CloseType or SmallCloseType:
				return KernelResult.SessionClosed;
			case ControlType or ControlWithContextType:
				_cursor = _dataStart + HeaderSize;
				Command = Word( _dataStart + 8 );
				Respond( address, size, Control(), false );
				return KernelResult.Success;
			case RequestType or RequestWithContextType:
				return Session.Domain != null ? RunDomain( address, size ) : RunPlain( address, size );
			case >= SmallRequestType:
				Command = (uint)(type - SmallRequestType);
				_cursor = _dataStart;
				uint result = Session.Service.Handle( this );
				if ( !_isBlocked )
					RespondSmall( address, size, result );
				return KernelResult.Success;
			default:
				return KernelResult.InvalidState;
		}
	}

	private uint RunPlain( ulong address, int size )
	{
		uint result = Invoke( Session.Service, _dataStart );
		if ( !_isBlocked )
			Respond( address, size, result, false );
		return KernelResult.Success;
	}

	private uint RunDomain( ulong address, int size )
	{
		int type = _input[_dataStart];
		uint id = Word( _dataStart + 4 );
		if ( type == 2 )
		{
			Session.Domain.Close( id );
			Respond( address, size, KernelResult.Success, true );
			return KernelResult.Success;
		}

		int objects = _dataStart + HeaderSize + BinaryPrimitives.ReadUInt16LittleEndian( _input.AsSpan( _dataStart + 2 ) );
		for ( int i = 0; type == InvokeType && i < _input[_dataStart + 1]; i++ )
			_objects.Add( Word( objects + i * sizeof( uint ) ) );

		uint result = Session.Domain.Get( id ) is { } service ? Invoke( service, _dataStart + HeaderSize ) : TargetNotFound;
		if ( !_isBlocked )
			Respond( address, size, result, true );
		return KernelResult.Success;
	}

	private uint Invoke( Service service, int header )
	{
		if ( Word( header ) != InputMagic )
			return InvalidHeader;

		Command = Word( header + 8 );
		_dataStart = header + HeaderSize;
		_cursor = _dataStart;
		return service.Handle( this );
	}

	private uint Control()
	{
		switch ( Command )
		{
			case 0:
				Write( Session.ConvertToDomain() );
				return KernelResult.Success;
			case 1:
				if ( Session.Domain?.Get( ReadUInt32() ) is not { } service )
					return TargetNotFound;
				_moved.Add( new Session( service ) );
				return KernelResult.Success;
			case 2 or 4:
				_moved.Add( Session.Clone() );
				return KernelResult.Success;
			case 3:
				Write( PointerBufferSize );
				return KernelResult.Success;
			default:
				return InvalidHeader;
		}
	}

	private uint Word( int offset ) => BinaryPrimitives.ReadUInt32LittleEndian( _input.AsSpan( offset ) );

	private int Parse()
	{
		_pointers.Clear();
		_sent.Clear();
		_received.Clear();
		_receiveList.Clear();
		_handles.Clear();
		_objects.Clear();
		SenderId = 0;

		uint first = Word( 0 );
		uint second = Word( 4 );
		int at = 8;
		if ( (second & 1u << 31) != 0 )
		{
			uint special = Word( at );
			at += 4;
			if ( (special & 1) != 0 )
			{
				SenderId = _kernel.ProcessId;
				at += 8;
			}

			for ( uint i = (special >> 1 & 15) + (special >> 5 & 15); i > 0; i--, at += 4 )
				_handles.Add( Word( at ) );
		}

		for ( uint i = first >> 16 & 15; i > 0; i--, at += 8 )
		{
			uint word = Word( at );
			ulong address = Word( at + 4 ) | (ulong)(word >> 12 & 15) << 32 | (ulong)(word >> 6 & 63) << 36;
			_pointers.Add( new IpcBuffer( address, word >> 16 ) );
		}

		at = ParseBuffers( at, first >> 20 & 15, _sent );
		at = ParseBuffers( at, first >> 24 & 15, _received );
		at += (int)(first >> 28) * BufferSize;

		_dataStart = (first & 0xFFFF) >= SmallRequestType ? at : at + 15 & ~15;
		at += (int)(second & 0x3FF) * 4;
		uint mode = second >> 10 & 15;
		for ( uint i = mode > 2 ? mode - 2 : mode == 2 ? 1u : 0; i > 0; i--, at += 8 )
			_receiveList.Add( new IpcBuffer( Word( at ) | (ulong)(Word( at + 4 ) & 0xFFFF) << 32, Word( at + 4 ) >> 16 ) );

		return (int)(first & 0xFFFF);
	}

	private int ParseBuffers( int at, uint count, List<IpcBuffer> target )
	{
		for ( ; count > 0; count--, at += BufferSize )
		{
			uint high = Word( at + 8 );
			ulong size = Word( at ) | (ulong)(high >> 24 & 15) << 32;
			ulong address = Word( at + 4 ) | (ulong)(high >> 28) << 32 | (ulong)(high >> 2 & 0x3FFFFF) << 36;
			target.Add( new IpcBuffer( address, size ) );
		}

		return at;
	}

	private void Respond( ulong address, int size, uint result, bool isDomain )
	{
		if ( result != KernelResult.Success )
			Discard();
		if ( !isDomain )
		{
			foreach ( Service service in _services )
				_moved.Add( new Session( service ) );
		}

		Span<byte> message = stackalloc byte[MessageSize];
		message.Clear();
		int payload = HeaderSize + _outputSize + 3 & ~3;
		if ( isDomain )
			payload += HeaderSize + _services.Count * 4;
		int at = WriteHeader( message, (HeaderSize + payload) / 4 ) + 15 & ~15;
		if ( isDomain )
		{
			BinaryPrimitives.WriteInt32LittleEndian( message[at..], _services.Count );
			at += HeaderSize;
		}

		BinaryPrimitives.WriteUInt32LittleEndian( message[at..], OutputMagic );
		BinaryPrimitives.WriteUInt32LittleEndian( message[(at + 8)..], result );
		at += HeaderSize;
		_output.AsSpan( 0, _outputSize ).CopyTo( message[at..] );
		at += _outputSize;
		if ( isDomain )
		{
			foreach ( Service service in _services )
			{
				BinaryPrimitives.WriteUInt32LittleEndian( message[at..], Session.Domain.Add( service ) );
				at += 4;
			}
		}

		Memory.Write( address, message[..Math.Min( size, MessageSize )] );
	}

	private void RespondSmall( ulong address, int size, uint result )
	{
		if ( result != KernelResult.Success )
			Discard();
		foreach ( Service service in _services )
			_moved.Add( new Session( service ) );

		Span<byte> message = stackalloc byte[MessageSize];
		message.Clear();
		int at = WriteHeader( message, (4 + _outputSize + 3) / 4 );
		BinaryPrimitives.WriteUInt32LittleEndian( message[at..], result );
		_output.AsSpan( 0, _outputSize ).CopyTo( message[(at + 4)..] );
		Memory.Write( address, message[..Math.Min( size, MessageSize )] );
	}

	private void Discard()
	{
		_outputSize = 0;
		_copied.Clear();
		_moved.Clear();
		_services.Clear();
	}

	private int WriteHeader( Span<byte> message, int words )
	{
		bool isSpecial = _copied.Count > 0 || _moved.Count > 0;
		BinaryPrimitives.WriteUInt32LittleEndian( message[4..], (uint)words | (isSpecial ? 1u << 31 : 0) );
		if ( !isSpecial )
			return 8;

		BinaryPrimitives.WriteUInt32LittleEndian( message[8..], (uint)(_copied.Count << 1 | _moved.Count << 5) );
		int at = 12;
		foreach ( KernelObject value in _copied )
		{
			BinaryPrimitives.WriteUInt32LittleEndian( message[at..], _kernel.Handles.Add( value ) );
			at += 4;
		}

		foreach ( KernelObject value in _moved )
		{
			BinaryPrimitives.WriteUInt32LittleEndian( message[at..], _kernel.Handles.Add( value ) );
			at += 4;
		}

		return at;
	}

	public uint Wait( Waitable waitable )
	{
		_isBlocked = true;
		_kernel.WaitAndRestart( Thread, waitable );
		return KernelResult.Success;
	}

	public IpcBuffer Sent( int index )
	{
		if ( index < _pointers.Count && _pointers[index].Size > 0 || index >= _sent.Count )
			return Pointer( index );

		return _sent[index];
	}

	public IpcBuffer Received( int index )
	{
		if ( index < _received.Count && _received[index].Size > 0 || index >= _receiveList.Count )
			return index < _received.Count ? _received[index] : default;

		return _receiveList[index];
	}

	public IpcBuffer Pointer( int index ) => index < _pointers.Count ? _pointers[index] : default;

	public T GetHandle<T>( int index ) where T : KernelObject => index < _handles.Count ? _kernel.Handles.Get<T>( _handles[index] ) : null;

	public T GetService<T>( int index ) where T : Service => index < _objects.Count ? Session.Domain.Get( _objects[index] ) as T : null;

	public string ReadText( IpcBuffer buffer )
	{
		ReadOnlySpan<byte> text = View( buffer );
		int length = text.IndexOf( (byte)0 );
		return Encoding.UTF8.GetString( length < 0 ? text : text[..length] );
	}

	public byte[] ReadBytes( IpcBuffer buffer )
	{
		byte[] data = new byte[buffer.Size];
		Memory.Read( buffer.Address, data );
		return data;
	}

	public ReadOnlySpan<byte> View( IpcBuffer buffer )
	{
		if ( (ulong)_scratch.Length < buffer.Size )
			_scratch = new byte[buffer.Size];
		Span<byte> data = _scratch.AsSpan( 0, (int)buffer.Size );
		Memory.Read( buffer.Address, data );
		return data;
	}

	public void WriteBytes( IpcBuffer buffer, ReadOnlySpan<byte> data )
	{
		if ( (ulong)data.Length > buffer.Size )
			data = data[..(int)buffer.Size];
		Memory.Write( buffer.Address, data );
	}

	public byte ReadByte() => _input[Advance( 1 )];

	public bool ReadBool() => ReadByte() != 0;

	public ushort ReadUInt16() => BinaryPrimitives.ReadUInt16LittleEndian( _input.AsSpan( Advance( 2 ) ) );

	public uint ReadUInt32() => Word( Advance( 4 ) );

	public int ReadInt32() => (int)ReadUInt32();

	public float ReadSingle() => BitConverter.UInt32BitsToSingle( ReadUInt32() );

	public ulong ReadUInt64() => BinaryPrimitives.ReadUInt64LittleEndian( _input.AsSpan( Advance( 8 ) ) );

	public long ReadInt64() => (long)ReadUInt64();

	public ReadOnlySpan<byte> ReadData( int size, int alignment ) => _input.AsSpan( Advance( size, alignment ), size );

	private int Advance( int size, int alignment = 0 )
	{
		_cursor = Align( _cursor - _dataStart, alignment == 0 ? size : alignment ) + _dataStart;
		int at = _cursor;
		_cursor += size;
		return at;
	}

	private static int Align( int offset, int alignment ) => offset + alignment - 1 & -alignment;

	private Span<byte> Reserve( int size, int alignment = 0 )
	{
		int at = Align( _outputSize, alignment == 0 ? size : alignment );
		_output.AsSpan( _outputSize, at + size - _outputSize ).Clear();
		_outputSize = at + size;
		return _output.AsSpan( at, size );
	}

	public void Write( byte value ) => Reserve( 1 )[0] = value;

	public void Write( bool value ) => Write( (byte)(value ? 1 : 0) );

	public void Write( ushort value ) => BinaryPrimitives.WriteUInt16LittleEndian( Reserve( 2 ), value );

	public void Write( uint value ) => BinaryPrimitives.WriteUInt32LittleEndian( Reserve( 4 ), value );

	public void Write( int value ) => Write( (uint)value );

	public void Write( float value ) => Write( BitConverter.SingleToUInt32Bits( value ) );

	public void Write( ulong value ) => BinaryPrimitives.WriteUInt64LittleEndian( Reserve( 8 ), value );

	public void Write( long value ) => Write( (ulong)value );

	public void Write( double value ) => Write( BitConverter.DoubleToUInt64Bits( value ) );

	public void Write( ReadOnlySpan<byte> value, int alignment ) => value.CopyTo( Reserve( value.Length, alignment ) );

	public void Return( Service service ) => _services.Add( service );

	public void ReturnCopy( KernelObject value ) => _copied.Add( value );
}
