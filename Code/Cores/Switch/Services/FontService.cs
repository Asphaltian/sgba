namespace Emulotl.Switch;

public sealed class FontService( SwitchConsole console ) : Service
{
	private const int SharedSize = 0x1100000;
	private const int HeaderSize = 8;
	private const uint IsLoaded = 1;
	private const uint FontTypes = 6;

	private readonly byte[] _font = console.ReadSystemFont();
	private SharedMemory _shared;

	public override uint Handle( IpcCall call )
	{
		switch ( call.Command )
		{
			case 0:
				return 0;
			case 1:
				return Reply( call, IsLoaded );
			case 2:
				return Reply( call, (uint)_font.Length );
			case 3:
				return Reply( call, (uint)HeaderSize );
			case 4:
				return Give( call, Share() );
			case 5:
				return List( call );
			default:
				return Unsupported( call );
		}
	}

	private SharedMemory Share()
	{
		if ( _shared != null )
			return _shared;

		_shared = new SharedMemory( console.Kernel.Space, SharedSize );
		_font.CopyTo( console.Kernel.Memory.GetPages( _shared.Offset + HeaderSize, _font.Length ) );
		return _shared;
	}

	private uint List( IpcCall call )
	{
		IpcBuffer types = call.Received( 0 );
		IpcBuffer offsets = call.Received( 1 );
		IpcBuffer sizes = call.Received( 2 );
		uint count = (uint)Math.Min( types.Size / 4, FontTypes );
		for ( uint i = 0; i < count; i++ )
		{
			call.Memory.Write32( types.Address + i * 4, i );
			call.Memory.Write32( offsets.Address + i * 4, HeaderSize );
			call.Memory.Write32( sizes.Address + i * 4, (uint)_font.Length );
		}

		call.Write( true );
		return Reply( call, count );
	}
}
