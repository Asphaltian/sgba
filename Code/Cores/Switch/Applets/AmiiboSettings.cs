namespace Emulotl.Switch;

public sealed class AmiiboSettings( AppletSession session ) : LibraryApplet( session )
{
	private const int ResultSize = 0x188;

	public override void Start() => Finish( new byte[ResultSize] );
}
