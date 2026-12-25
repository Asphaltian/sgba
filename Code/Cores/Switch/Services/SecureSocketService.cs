namespace Emulotl.Switch;

public sealed class SecureSocketService : Service
{
	public override uint Handle( IpcCall call ) => call.Command switch
	{
		0 or 100 => Open( call, new SecureSocketContext() ),
		1 => Reply( call, 0u ),
		5 => 0,
		_ => Unsupported( call ),
	};
}

public sealed class SecureSocketContext : Service
{
	private ulong _lastCertificate;

	public override uint Handle( IpcCall call ) => call.Command switch
	{
		0 or 6 or 7 or 9 or 10 or 11 => 0,
		1 or 3 => Reply( call, 0u ),
		2 => Open( call, new SecureSocket() ),
		4 or 5 or 8 => Reply( call, ++_lastCertificate ),
		_ => Unsupported( call ),
	};
}

public sealed class SecureSocket : Service
{
	private const uint NoSocket = 123 | 103 << 9;

	public override uint Handle( IpcCall call ) => call.Command switch
	{
		0 => Reply( call, uint.MaxValue ),
		1 or 2 or 3 or 17 or 20 or 22 => 0,
		>= 8 and <= 16 => NoSocket,
		_ => Unsupported( call ),
	};
}
