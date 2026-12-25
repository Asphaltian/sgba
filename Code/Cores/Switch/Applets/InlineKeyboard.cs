using System.Buffers.Binary;
using System.Text;

namespace Emulotl.Switch;

public sealed class InlineKeyboard( AppletSession session ) : LibraryApplet( session )
{
	private enum State : uint
	{
		Uninitialized,
		Initialized,
		Appearing,
		Shown,
		Disappearing,
	}

	private enum Reply : uint
	{
		FinishedInitialize = 0,
		Default = 1,
		ChangedString = 2,
		MovedCursor = 3,
		DecidedEnter = 5,
		DecidedCancel = 6,
		ChangedStringUtf8 = 7,
		MovedCursorUtf8 = 8,
		DecidedEnterUtf8 = 9,
		ReleasedWords = 11,
		UnsetDictionaries = 12,
	}

	private const uint FinalizeRequest = 4;
	private const uint SetWordsRequest = 6;
	private const uint SetDictionaryRequest = 7;
	private const uint CalculateRequest = 10;
	private const uint SetDictionariesRequest = 11;
	private const uint UnsetDictionariesRequest = 12;
	private const uint UseChangedStringV2Request = 13;
	private const uint UseMovedCursorV2Request = 14;

	private const uint Initialize = 1 << 0;
	private const uint Appear = 1 << 2;
	private const uint SetText = 1 << 3;
	private const uint SetCaret = 1 << 4;
	private const uint SetEncoding = 1 << 5;
	private const uint Disappear = 1 << 7;

	private const int ArgumentSize = 0x4A0;
	private const int FlagsOffset = 8;
	private const int CaretOffset = 0x1C;
	private const int AppearOffset = 0x20;
	private const int TextOffset = 0x68;
	private const int ExtendedTextOffset = 0x90;
	private const int TextLength = 505;
	private const int TextSize = 1012;
	private const int CancelDisabledOffset = 0x1B;
	private const int MaxLengthOffset = 0x20;
	private const int MinLengthOffset = 0x24;
	private const int LineBreakOffset = 0x28;
	private const int AppearSize = 0x48;

	private const int HeaderSize = 8;
	private const int Utf16Size = 0x3EC;
	private const int Utf8Size = 0x7D4;
	private const int NoRange = -1;

	private State _state;
	private string _text = string.Empty;
	private int _caret;
	private bool _isUtf8;

	public override bool IsCovering => false;

	public override void Start() { }

	public override void Update()
	{
		if ( Prompt is not TextPrompt prompt )
			return;

		if ( prompt.TakeTyped() is { } edit )
		{
			bool isChanged = edit.Text != _text;
			(_text, _caret) = (edit.Text, edit.Caret);
			SendEdit( isChanged );
		}

		if ( prompt.IsClosed )
			Close( prompt );
	}

	private void Close( TextPrompt prompt )
	{
		Prompt = null;
		_state = State.Disappearing;
		if ( prompt.IsAccepted )
		{
			_text = prompt.Text;
			SendText( _isUtf8 ? Reply.DecidedEnterUtf8 : Reply.DecidedEnter, 0 );
		}
		else
		{
			Send( Reply.DecidedCancel, 0 );
		}

		Send( Reply.Default, 0 );
		_state = State.Initialized;
	}

	public override void Receive( byte[] data )
	{
		uint request = data.Length < sizeof( uint ) ? 0 : KeyboardData.ReadWord( data, 0 );
		switch ( request )
		{
			case FinalizeRequest:
				_state = State.Uninitialized;
				Exit();
				break;
			case SetWordsRequest:
				Send( Reply.ReleasedWords, 0 );
				break;
			case CalculateRequest when data.Length >= sizeof( uint ) + ArgumentSize:
				Calculate( data.AsSpan( sizeof( uint ) ) );
				break;
			case UnsetDictionariesRequest:
				Send( Reply.UnsetDictionaries, 0 );
				break;
			case SetDictionaryRequest or SetDictionariesRequest or UseChangedStringV2Request or UseMovedCursorV2Request:
				break;
			default:
				EmuLog.Write( LogCategory.Core, LogLevel.Stub, $"Inline keyboard has no request {request} of {data.Length} bytes" );
				Send( Reply.Default, 0 );
				break;
		}
	}

	private void Calculate( ReadOnlySpan<byte> data )
	{
		uint flags = KeyboardData.ReadWord( data, FlagsOffset );
		int textOffset = data.Length > ArgumentSize ? ExtendedTextOffset : TextOffset;
		if ( (flags & Initialize) != 0 )
		{
			Send( Reply.FinishedInitialize, 1 )[HeaderSize] = 1;
			_state = State.Initialized;
		}

		if ( (flags & SetText) != 0 )
		{
			_text = KeyboardData.ReadText( data, textOffset, TextLength );
			_caret = _text.Length;
		}

		if ( (flags & SetCaret) != 0 )
			_caret = Math.Clamp( (int)KeyboardData.ReadWord( data, CaretOffset ), 0, _text.Length );
		if ( (flags & SetEncoding) != 0 )
			_isUtf8 = data[textOffset + TextSize] != 0;

		if ( (flags & Appear) != 0 )
		{
			Show( data.Slice( AppearOffset, AppearSize ) );
			_state = State.Shown;
			SendEdit( true );
		}
		else if ( (flags & Disappear) != 0 )
		{
			Prompt = null;
			_state = State.Initialized;
		}
		else if ( (flags & (SetText | SetCaret)) != 0 && Prompt is TextPrompt prompt )
		{
			prompt.Give( new TextEdit( _text, _caret ) );
		}

		Send( Reply.Default, 0 );
	}

	private void Show( ReadOnlySpan<byte> data )
	{
		TextPrompt prompt = new()
		{
			Submit = KeyboardData.ReadLabel( data, KeyboardData.SubmitOffset, KeyboardData.SubmitLength ),
			MinLength = KeyboardData.ReadMinLength( data, MinLengthOffset ),
			MaxLength = KeyboardData.ReadMaxLength( data, MaxLengthOffset ),
			IsNumeric = KeyboardData.IsNumeric( data ),
			IsAscii = KeyboardData.IsAscii( data ),
			HasLines = data[LineBreakOffset] != 0,
			AllowsLineBreaks = data[LineBreakOffset] != 0,
			CanCancel = data[CancelDisabledOffset] == 0,
			IsInline = true,
			LeftKey = KeyboardData.ReadKey( data, KeyboardData.LeftKeyOffset ),
			RightKey = KeyboardData.ReadKey( data, KeyboardData.RightKeyOffset ),
			Limits = (TextLimits)KeyboardData.ReadWord( data, KeyboardData.LimitsOffset ),
		};
		prompt.Give( new TextEdit( _text, _caret ) );
		Prompt = prompt;
	}

	private void SendEdit( bool isChanged )
	{
		int caretOffset = isChanged ? 2 * sizeof( int ) : 0;
		Reply reply = isChanged
			? _isUtf8 ? Reply.ChangedStringUtf8 : Reply.ChangedString
			: _isUtf8 ? Reply.MovedCursorUtf8 : Reply.MovedCursor;
		Span<byte> extra = SendText( reply, caretOffset + sizeof( int ) );
		if ( isChanged )
		{
			BinaryPrimitives.WriteInt32LittleEndian( extra, NoRange );
			BinaryPrimitives.WriteInt32LittleEndian( extra[sizeof( int )..], NoRange );
		}

		BinaryPrimitives.WriteInt32LittleEndian( extra[caretOffset..], _caret );
	}

	private Span<byte> SendText( Reply reply, int extraSize )
	{
		int size = _isUtf8 ? Utf8Size : Utf16Size;
		byte[] data = Send( reply, size + sizeof( int ) + extraSize );
		KeyboardData.WriteText( data.AsSpan( HeaderSize, size ), _text, _isUtf8 ? Encoding.UTF8 : Encoding.Unicode );
		BinaryPrimitives.WriteInt32LittleEndian( data.AsSpan( HeaderSize + size ), _text.Length );
		return data.AsSpan( HeaderSize + size + sizeof( int ) );
	}

	private byte[] Send( Reply reply, int size )
	{
		byte[] data = new byte[HeaderSize + size];
		BinaryPrimitives.WriteUInt32LittleEndian( data, (uint)_state );
		BinaryPrimitives.WriteUInt32LittleEndian( data.AsSpan( sizeof( uint ) ), (uint)reply );
		Session.InteractiveOutput.Push( data );
		return data;
	}
}
