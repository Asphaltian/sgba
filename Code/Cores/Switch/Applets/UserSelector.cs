namespace Emulotl.Switch;

public sealed class UserSelector( AppletSession session ) : LibraryApplet( session )
{
	private const int ResultSize = 24;
	private const int UserOffset = 8;

	public override void Start()
	{
		byte[] result = new byte[ResultSize];
		AccountService.User.CopyTo( result.AsSpan( UserOffset ) );
		Finish( result );
	}
}
