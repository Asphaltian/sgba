namespace Emulotl.Switch;

public sealed class EmptyApplet( AppletSession session ) : LibraryApplet( session )
{
	private const int ResultSize = 8;

	public override void Start() => Finish( new byte[ResultSize] );
}
