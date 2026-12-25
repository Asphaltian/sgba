using System.Buffers.Binary;

namespace Emulotl.Switch;

public sealed class ControllerSupport( AppletSession session ) : LibraryApplet( session )
{
	private const int ModeOffset = 10;
	private const byte SupportMode = 0;
	private const int SingleModeOffset = 5;
	private const int ArgumentSize = 7;
	private const int OtherResultSize = 8;
	private const int ResultSize = 12;
	private const uint HandheldId = 0x20;

	public override void Start()
	{
		byte[] mode = Session.GetArgument( 1 );
		if ( mode.Length > ModeOffset && mode[ModeOffset] != SupportMode )
		{
			Finish( new byte[OtherResultSize] );
			return;
		}

		byte[] argument = Session.GetArgument( 2 );
		if ( argument.Length >= ArgumentSize && argument[SingleModeOffset] == 0 && (sbyte)argument[0] > 1 )
			Prompt = new MessagePrompt { Message = "#applet.controllers" };
		else
			OnAnswered();
	}

	protected override void OnAnswered()
	{
		byte[] result = new byte[ResultSize];
		result[0] = 1;
		BinaryPrimitives.WriteUInt32LittleEndian( result.AsSpan( 4 ), HandheldId );
		Finish( result );
	}
}
