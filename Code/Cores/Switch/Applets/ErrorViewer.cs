using System.Buffers.Binary;
using System.Text;

namespace Emulotl.Switch;

public sealed class ErrorViewer( AppletSession session ) : LibraryApplet( session )
{
	private const byte SystemData = 0;
	private const byte SystemError = 1;
	private const byte ApplicationError = 2;
	private const int IsErrorCodeOffset = 6;
	private const int CodeOffset = 8;
	private const int ResultOffset = 16;
	private const int SystemMessageOffset = 0x18;
	private const int ApplicationMessageOffset = 0x14;
	private const int MessageSize = 0x800;
	private const uint FirstModule = 2000;
	private const int DetailsChoice = 0;

	private string _title;
	private string _code;
	private string _details;

	public override void Start()
	{
		ReadOnlySpan<byte> argument = Session.GetArgument( 1 );
		string message = string.Empty;
		_title = "#applet.error.code";
		switch ( argument.Length > ResultOffset + 3 ? argument[0] : byte.MaxValue )
		{
			case SystemData:
				_code = argument[IsErrorCodeOffset] != 0 ? ReadCode( argument[CodeOffset..] ) : DescribeResult( ReadWord( argument, ResultOffset ) );
				break;
			case SystemError:
				_code = ReadCode( argument[CodeOffset..] );
				message = ReadText( argument, SystemMessageOffset );
				_details = ReadText( argument, SystemMessageOffset + MessageSize );
				break;
			case ApplicationError:
				_title = "#applet.error.number";
				_code = ReadWord( argument, CodeOffset ).ToString();
				message = ReadText( argument, ApplicationMessageOffset );
				_details = ReadText( argument, ApplicationMessageOffset + MessageSize );
				break;
			default:
				_title = null;
				break;
		}

		Show( message, !string.IsNullOrWhiteSpace( _details ) );
	}

	protected override void OnAnswered()
	{
		if ( Prompt is MessagePrompt { Choices.Length: > 1, Choice: DetailsChoice } )
			Show( _details, false );
		else
			Exit();
	}

	private void Show( string message, bool hasDetails ) => Prompt = new MessagePrompt
	{
		Title = _title,
		Code = _code,
		Message = string.IsNullOrWhiteSpace( message ) ? "#applet.error.message" : message,
		Choices = hasDetails ? ["#prompt.details", "#prompt.ok"] : ["#prompt.ok"],
		BackChoice = hasDetails ? 1 : 0,
	};

	private static string ReadCode( ReadOnlySpan<byte> code ) => $"{ReadWord( code, 0 )}-{ReadWord( code, 4 ):0000}";

	private static string DescribeResult( uint result ) => $"{(result & 0x1FF) + FirstModule}-{result >> 9 & 0x1FFF:0000}";

	private static uint ReadWord( ReadOnlySpan<byte> data, int offset ) => BinaryPrimitives.ReadUInt32LittleEndian( data[offset..] );

	private static string ReadText( ReadOnlySpan<byte> data, int offset )
	{
		if ( data.Length <= offset )
			return string.Empty;

		ReadOnlySpan<byte> text = data.Slice( offset, Math.Min( MessageSize, data.Length - offset ) );
		int length = text.IndexOf( (byte)0 );
		return Encoding.UTF8.GetString( length < 0 ? text : text[..length] ).Trim();
	}
}
