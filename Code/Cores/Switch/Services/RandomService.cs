namespace Emulotl.Switch;

public sealed class RandomService : Service
{
	public override uint Handle( IpcCall call )
	{
		if ( call.Command != 0 )
			return Unsupported( call );

		IpcBuffer target = call.Received( 0 );
		byte[] data = new byte[target.Size];
		Random.Shared.NextBytes( data );
		call.WriteBytes( target, data );
		return 0;
	}
}
