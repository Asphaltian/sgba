using System.Buffers.Binary;

namespace Emulotl.Switch;

public sealed class DeliveryCacheFactory( Kernel kernel ) : Service
{
	public override uint Handle( IpcCall call ) => call.Command switch
	{
		0 => Open( call, new DeliveryCacheSync( kernel ) ),
		1 or 2 => Open( call, new DeliveryCacheStorage() ),
		_ => Unsupported( call ),
	};
}

public sealed class DeliveryCacheSync( Kernel kernel ) : Service
{
	public override uint Handle( IpcCall call ) => call.Command switch
	{
		10100 or 10101 => Open( call, new DeliveryCacheProgress( kernel ) ),
		_ => Unsupported( call ),
	};
}

public sealed class DeliveryCacheProgress( Kernel kernel ) : Service
{
	private const int StatusSize = 0x200;
	private const int Done = 9;

	private readonly KernelEvent _changed = new( kernel );

	public override uint Handle( IpcCall call )
	{
		switch ( call.Command )
		{
			case 0:
				return Give( call, _changed );
			case 1:
				Span<byte> status = stackalloc byte[StatusSize];
				status.Clear();
				BinaryPrimitives.WriteInt32LittleEndian( status, Done );
				call.WriteBytes( call.Received( 0 ), status );
				return 0;
			default:
				return Unsupported( call );
		}
	}
}

public sealed class DeliveryCacheStorage : Service
{
	public override uint Handle( IpcCall call ) => call.Command switch
	{
		0 => Open( call, new DeliveryCacheFile() ),
		1 => Open( call, new DeliveryCacheDirectory() ),
		10 => Reply( call, 0u ),
		_ => Unsupported( call ),
	};
}

public sealed class DeliveryCacheFile : Service
{
	private const uint NotFound = 122 | 2 << 9;
	private const uint NotOpen = 122 | 7 << 9;

	public override uint Handle( IpcCall call ) => call.Command switch
	{
		0 => NotFound,
		1 or 2 or 3 => NotOpen,
		_ => Unsupported( call ),
	};
}

public sealed class DeliveryCacheDirectory : Service
{
	private const uint NotFound = 122 | 2 << 9;
	private const uint NotOpen = 122 | 7 << 9;

	public override uint Handle( IpcCall call ) => call.Command switch
	{
		0 => NotFound,
		1 or 2 => NotOpen,
		_ => Unsupported( call ),
	};
}
