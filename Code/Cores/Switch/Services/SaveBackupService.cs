namespace Emulotl.Switch;

public sealed class SaveBackupService : Service
{
	private const uint NullArgument = 179 | 100 << 9;
	private const uint NotInitialized = 179 | 101 << 9;
	private const int UserSize = 16;
	private const byte Enabled = 1;
	private const byte Disabled = 2;

	private readonly HashSet<Guid> _users = new();
	private bool _isInitialized;

	public override uint Handle( IpcCall call )
	{
		switch ( call.Command )
		{
			case 0:
				_isInitialized = true;
				return 0;
			case 13:
				return ReadUser( call, out Guid user ) is var failure and not 0 ? failure : Reply( call, _users.Contains( user ) ? Enabled : Disabled );
			case 14:
				return SetEnabled( call );
			default:
				return Unsupported( call );
		}
	}

	private uint SetEnabled( IpcCall call )
	{
		if ( ReadUser( call, out Guid user ) is var failure and not 0 )
			return failure;

		if ( call.ReadBool() )
			_users.Add( user );
		else
			_users.Remove( user );

		return 0;
	}

	private uint ReadUser( IpcCall call, out Guid user )
	{
		user = new Guid( call.ReadData( UserSize, 8 ) );
		if ( !_isInitialized )
			return NotInitialized;

		return user == Guid.Empty ? NullArgument : 0;
	}
}
