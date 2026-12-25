namespace Emulotl.Switch;

public abstract class LibraryApplet( AppletSession session )
{
	private const int InitializeSize = 8;

	public bool IsRunning { get; private set; } = true;
	public SystemPrompt Prompt { get; protected set; }

	public virtual bool IsCovering => true;

	protected AppletSession Session => session;

	public static LibraryApplet Create( uint id, AppletSession session )
	{
		switch ( id )
		{
			case 0x0B:
				return new AmiiboSettings( session );
			case 0x0C:
				return new ControllerSupport( session );
			case 0x0E:
				return new ErrorViewer( session );
			case 0x10:
				return new UserSelector( session );
			case 0x11:
				return session.GetArgument( 1 ).Length == InitializeSize ? new InlineKeyboard( session ) : new SoftwareKeyboard( session );
			case 0x13 or 0x14 or 0x17:
				return new WebViewer( session );
			default:
				EmuLog.Write( LogCategory.Core, LogLevel.Stub, $"Library applet 0x{id:X} closes at once" );
				return new EmptyApplet( session );
		}
	}

	public abstract void Start();

	public virtual void Receive( byte[] data ) { }

	public virtual void Update()
	{
		if ( Prompt is { IsClosed: true } )
			OnAnswered();
	}

	public void Exit()
	{
		if ( !IsRunning )
			return;

		IsRunning = false;
		Prompt = null;
		session.StateChanged.Signal();
	}

	protected virtual void OnAnswered() => Exit();

	protected void Finish( byte[] output )
	{
		session.Output.Push( output );
		Exit();
	}
}
