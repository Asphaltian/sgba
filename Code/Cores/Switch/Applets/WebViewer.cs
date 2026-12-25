using System.Buffers.Binary;

namespace Emulotl.Switch;

public sealed class WebViewer( AppletSession session ) : LibraryApplet( session )
{
	private const int VersionOffset = 8;
	private const int KindOffset = 4;
	private const uint ShareKind = 4;
	private const uint WebKind = 5;
	private const uint ShareVersion = 0x30000;
	private const uint WebVersion = 0x80000;
	private const ushort ExitReason = 1;
	private const int ReplySize = 0x1010;
	private const int TaggedReplySize = 0x2000;

	public override void Start() => Prompt = new MessagePrompt { Message = "#applet.web" };

	protected override void OnAnswered()
	{
		uint version = ReadWord( Session.GetArgument( 0 ), VersionOffset );
		uint kind = ReadWord( Session.GetArgument( 1 ), KindOffset );
		if ( kind == WebKind && version >= WebVersion || kind == ShareKind && version >= ShareVersion )
			Finish( BuildTaggedReply( kind ) );
		else
			Finish( new byte[ReplySize] );
	}

	private static byte[] BuildTaggedReply( uint kind )
	{
		byte[] reply = new byte[TaggedReplySize];
		BinaryPrimitives.WriteUInt16LittleEndian( reply, 1 );
		BinaryPrimitives.WriteUInt32LittleEndian( reply.AsSpan( KindOffset ), kind );
		BinaryPrimitives.WriteUInt16LittleEndian( reply.AsSpan( 8 ), ExitReason );
		BinaryPrimitives.WriteUInt16LittleEndian( reply.AsSpan( 10 ), sizeof( uint ) );
		return reply;
	}

	private static uint ReadWord( byte[] data, int offset ) => data.Length >= offset + 4 ? BinaryPrimitives.ReadUInt32LittleEndian( data.AsSpan( offset ) ) : 0;
}
