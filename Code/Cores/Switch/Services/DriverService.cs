namespace Emulotl.Switch;

public sealed class DriverService( SwitchConsole console ) : Service
{
	private const int StackLimit = 0x200;

	private readonly List<uint> _opened = new();

	public override uint Handle( IpcCall call )
	{
		switch ( call.Command )
		{
			case 0:
				return OpenDevice( call );
			case 1:
				return Control( call, default, default );
			case 2:
				return CloseDevice( call );
			case 3:
				return Reply( call, DriverResult.Success );
			case 4:
				return GetEvent( call );
			case 5:
			case 8:
				return Reply( call, DriverResult.Success );
			case 6:
				call.Write( 0ul );
				call.Write( 0ul );
				call.Write( 0ul );
				call.Write( 0ul );
				return Reply( call, DriverResult.Success );
			case 11:
				return Control( call, call.Sent( 1 ), default );
			case 12:
				return Control( call, default, call.Received( 1 ) );
			case 13:
				return 0;
			default:
				return Unsupported( call );
		}
	}

	public override void OnClosed()
	{
		foreach ( uint descriptor in _opened )
			console.Driver.Close( descriptor );
		_opened.Clear();
	}

	private uint OpenDevice( IpcCall call )
	{
		string path = call.ReadText( call.Sent( 0 ) );
		uint descriptor = console.Driver.Open( path );
		if ( descriptor == 0 )
		{
			EmuLog.Write( LogCategory.Hardware, LogLevel.Stub, $"Device {path} is not available" );
			call.Write( 0u );
			return Reply( call, DriverResult.FileOperationFailed );
		}

		_opened.Add( descriptor );
		call.Write( descriptor );
		return Reply( call, DriverResult.Success );
	}

	private uint CloseDevice( IpcCall call )
	{
		uint descriptor = call.ReadUInt32();
		if ( !_opened.Remove( descriptor ) )
			return Reply( call, DriverResult.BadParameter );

		console.Driver.Close( descriptor );
		return Reply( call, DriverResult.Success );
	}

	private uint Control( IpcCall call, IpcBuffer extraInput, IpcBuffer extraOutput )
	{
		uint descriptor = call.ReadUInt32();
		uint request = call.ReadUInt32();
		if ( console.Driver.Find( descriptor ) is not { } device )
			return Reply( call, DriverResult.BadParameter );

		int size = (int)(request >> 16 & 0x3FFF);
		Span<byte> data = size <= StackLimit ? stackalloc byte[size] : new byte[size];
		data.Clear();
		IpcBuffer source = call.Sent( 0 );
		if ( (request & 1u << 30) != 0 && source.Size > 0 )
			call.Memory.Read( source.Address, data[..(int)Math.Min( source.Size, (ulong)size )] );

		ReadOnlySpan<byte> input = extraInput.Size > 0 ? call.View( extraInput ) : [];
		byte[] output = extraOutput.Size > 0 ? new byte[extraOutput.Size] : [];
		uint result = device.Control( request, data, input, output );
		if ( (request & 1u << 31) != 0 )
			call.WriteBytes( call.Received( 0 ), data );
		if ( extraOutput.Size > 0 )
			call.WriteBytes( extraOutput, output );
		return Reply( call, result );
	}

	private uint GetEvent( IpcCall call )
	{
		KernelEvent signal = console.Driver.Find( call.ReadUInt32() )?.GetEvent( call.ReadUInt32() );
		if ( signal == null )
			return Reply( call, DriverResult.BadParameter );

		call.ReturnCopy( signal );
		return Reply( call, DriverResult.Success );
	}
}
