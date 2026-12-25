using System.Buffers.Binary;
using System.Text;

namespace Emulotl.Switch;

public sealed class SoftwareKeyboard( AppletSession session ) : LibraryApplet( session )
{
	private const int ConfigurationSize = 0x3E0;
	private const int CaretOffset = 0x20;
	private const int HeaderOffset = 0x24;
	private const int HeaderLength = 64;
	private const int SubtitleOffset = 0xA6;
	private const int SubtitleLength = 128;
	private const int GuideOffset = 0x1A8;
	private const int GuideLength = 256;
	private const int MaxLengthOffset = 0x3AC;
	private const int MinLengthOffset = 0x3B0;
	private const int FormOffset = 0x3B8;
	private const int LineBreakOffset = 0x3BC;
	private const int Utf8Offset = 0x3BD;
	private const int TextOffset = 0x3C0;
	private const int TextLengthOffset = 0x3C4;
	private const int CheckOffset = 0x3D0;
	private const uint LineForm = 0;
	private const int CheckSize = 0x7D4;
	private const int CheckTextOffset = 8;
	private const int ResultSize = 0x7D8;
	private const int ResultTextOffset = 4;
	private const uint Accepted = 0;
	private const uint Cancelled = 1;
	private const uint ShowsFailure = 1;
	private const uint AsksToConfirm = 2;
	private const int ConfirmChoice = 1;

	private readonly byte[] _configuration = new byte[ConfigurationSize];
	private string _text;
	private bool _isChecking;

	private Encoding Encoding => _configuration[Utf8Offset] != 0 ? Encoding.UTF8 : Encoding.Unicode;

	public override void Start()
	{
		byte[] argument = Session.GetArgument( 1 );
		argument.AsSpan( 0, Math.Min( argument.Length, ConfigurationSize ) ).CopyTo( _configuration );
		int offset = (int)KeyboardData.ReadWord( _configuration, TextOffset );
		int length = (int)KeyboardData.ReadWord( _configuration, TextLengthOffset );
		_text = KeyboardData.ReadText( Session.GetArgument( 2 ), offset, Math.Clamp( length, 0, KeyboardData.MaxLength ) );
		Open( KeyboardData.ReadWord( _configuration, CaretOffset ) == 0 ? 0 : _text.Length );
	}

	private void Open( int caret )
	{
		ReadOnlySpan<byte> data = _configuration;
		int maxLength = KeyboardData.ReadMaxLength( data, MaxLengthOffset );
		bool hasLines = KeyboardData.ReadWord( data, FormOffset ) != LineForm;
		TextPrompt prompt = new()
		{
			Header = KeyboardData.ReadLabel( data, HeaderOffset, HeaderLength ),
			Subtitle = KeyboardData.ReadLabel( data, SubtitleOffset, SubtitleLength ),
			Guide = KeyboardData.ReadLabel( data, GuideOffset, GuideLength ),
			Submit = KeyboardData.ReadLabel( data, KeyboardData.SubmitOffset, KeyboardData.SubmitLength ),
			MinLength = KeyboardData.ReadMinLength( data, MinLengthOffset ),
			MaxLength = maxLength,
			ShowsLength = KeyboardData.ReadWord( data, MaxLengthOffset ) != 0,
			IsNumeric = KeyboardData.IsNumeric( data ),
			IsAscii = KeyboardData.IsAscii( data ),
			HasLines = hasLines,
			AllowsLineBreaks = hasLines && data[LineBreakOffset] != 0,
			LeftKey = KeyboardData.ReadKey( data, KeyboardData.LeftKeyOffset ),
			RightKey = KeyboardData.ReadKey( data, KeyboardData.RightKeyOffset ),
			Limits = (TextLimits)KeyboardData.ReadWord( data, KeyboardData.LimitsOffset ),
		};
		prompt.Give( new TextEdit( _text, caret ) );
		Prompt = prompt;
	}

	protected override void OnAnswered()
	{
		if ( _isChecking )
			return;

		switch ( Prompt )
		{
			case TextPrompt { IsAccepted: true } prompt:
				_text = prompt.Text;
				if ( _configuration[CheckOffset] != 0 )
					AskGame();
				else
					Finish( Accepted );
				break;
			case MessagePrompt { Choice: ConfirmChoice }:
				Finish( Accepted );
				break;
			case MessagePrompt:
				Open( _text.Length );
				break;
			default:
				Finish( Cancelled );
				break;
		}
	}

	public override void Receive( byte[] data )
	{
		if ( !_isChecking || data.Length < ResultTextOffset )
			return;

		_isChecking = false;
		uint verdict = KeyboardData.ReadWord( data, 0 );
		string message = KeyboardData.ReadText( data, ResultTextOffset, KeyboardData.MaxLength );
		switch ( verdict )
		{
			case Accepted:
				Finish( Accepted );
				break;
			case ShowsFailure:
				Prompt = new MessagePrompt { Message = message };
				break;
			case AsksToConfirm:
				Prompt = new MessagePrompt { Message = message, Choices = ["#prompt.cancel", "#prompt.ok"] };
				break;
			default:
				Open( _text.Length );
				break;
		}
	}

	private void AskGame()
	{
		_isChecking = true;
		byte[] request = new byte[CheckSize];
		BinaryPrimitives.WriteInt64LittleEndian( request, Encoding.GetByteCount( _text ) + CheckTextOffset );
		KeyboardData.WriteText( request.AsSpan( CheckTextOffset ), _text, Encoding );
		Session.InteractiveOutput.Push( request );
	}

	private void Finish( uint result )
	{
		byte[] output = new byte[ResultSize];
		BinaryPrimitives.WriteUInt32LittleEndian( output, result );
		KeyboardData.WriteText( output.AsSpan( ResultTextOffset ), _text, Encoding );
		Finish( output );
	}
}
