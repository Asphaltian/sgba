using System.Buffers.Binary;

namespace Emulotl.Switch;

public sealed class AudioOutManager( SwitchConsole console ) : Service
{
	private const uint DeviceNotFound = 153 | 1 << 9;
	private const uint UnsupportedSampleRate = 153 | 3 << 9;
	private const uint UnsupportedChannels = 153 | 10 << 9;
	private const uint SixteenBit = 2;
	private const uint IsStopped = 1;

	private static ReadOnlySpan<byte> DeviceName => "DeviceOut\0"u8;

	public override uint Handle( IpcCall call )
	{
		switch ( call.Command )
		{
			case 0:
			case 2:
				call.WriteBytes( call.Received( 0 ), DeviceName );
				return Reply( call, 1u );
			case 1:
			case 3:
				return OpenStream( call );
			default:
				return Unsupported( call );
		}
	}

	private uint OpenStream( IpcCall call )
	{
		string device = call.ReadText( call.Sent( 0 ) );
		if ( device.Length > 0 && device != "DeviceOut" )
			return DeviceNotFound;

		uint rate = call.ReadUInt32();
		if ( rate != 0 && rate != AudioMixer.Rate )
			return UnsupportedSampleRate;

		uint channels = call.ReadUInt32() & 0xFFFF;
		if ( channels == 0 )
			channels = 2;
		if ( channels is not (1 or 2 or 6) )
			return UnsupportedChannels;

		call.WriteBytes( call.Received( 0 ), DeviceName );
		call.Write( (uint)AudioMixer.Rate );
		call.Write( channels );
		call.Write( SixteenBit );
		call.Write( IsStopped );
		return Open( call, new AudioOutService( console, new AudioStream( console.Kernel, (int)channels ) ) );
	}
}

public sealed class AudioOutService : Service
{
	private const uint RingFull = 153 | 8 << 9;
	private const uint OperationFailed = 153 | 2 << 9;
	private const int DescriptionSize = 0x28;

	private readonly SwitchConsole _console;
	private readonly AudioStream _stream;

	public AudioOutService( SwitchConsole console, AudioStream stream )
	{
		_console = console;
		_stream = stream;
		_console.Mixer.Add( stream );
	}

	public override uint Handle( IpcCall call )
	{
		switch ( call.Command )
		{
			case 0:
				return Reply( call, _stream.IsStarted ? 0u : 1u );
			case 1:
				if ( _stream.IsStarted )
					return OperationFailed;
				_stream.IsStarted = true;
				return 0;
			case 2:
				_stream.IsStarted = false;
				_stream.Flush();
				return 0;
			case 3:
			case 7:
				return Append( call );
			case 4:
				return Give( call, _stream.Released );
			case 5:
			case 8:
				return Release( call );
			case 6:
				return Reply( call, _stream.Contains( call.ReadUInt64() ) );
			case 9:
				return Reply( call, (uint)_stream.PendingCount );
			case 10:
				return Reply( call, _stream.PlayedSamples );
			case 11:
				return Reply( call, _stream.Flush() );
			case 12:
				_stream.Volume = Math.Clamp( call.ReadSingle(), 0f, 1f );
				return 0;
			case 13:
				call.Write( _stream.Volume );
				return 0;
			default:
				return Unsupported( call );
		}
	}

	public override void OnClosed() => _console.Mixer.Remove( _stream );

	private uint Append( IpcCall call )
	{
		if ( _stream.PendingCount == AudioStream.MaximumBuffers )
			return RingFull;

		Span<byte> description = stackalloc byte[DescriptionSize];
		call.Memory.Read( call.Sent( 0 ).Address, description );
		ulong address = BinaryPrimitives.ReadUInt64LittleEndian( description[8..] );
		ulong size = BinaryPrimitives.ReadUInt64LittleEndian( description[24..] );
		_stream.Append( new AudioBuffer( call.ReadUInt64(), address, (int)Math.Min( size, int.MaxValue ) ) );
		return 0;
	}

	private uint Release( IpcCall call )
	{
		IpcBuffer target = call.Received( 0 );
		uint count = 0;
		if ( target.Size >= sizeof( ulong ) )
			call.Memory.Write64( target.Address, 0 );
		while ( (count + 1) * sizeof( ulong ) <= target.Size && _stream.TryRelease( out ulong tag ) )
			call.Memory.Write64( target.Address + count++ * sizeof( ulong ), tag );
		return Reply( call, count );
	}
}
