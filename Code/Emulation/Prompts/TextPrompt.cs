using System.Threading;

namespace Emulotl;

public sealed record TextEdit( string Text, int Caret );

public sealed class TextPrompt : SystemPrompt
{
	private TextEdit _given;
	private TextEdit _typed;

	public string Header { get; init; }
	public string Subtitle { get; init; }
	public string Guide { get; init; }
	public string Submit { get; init; }
	public int MinLength { get; init; }
	public int MaxLength { get; init; }
	public bool ShowsLength { get; init; }
	public bool IsNumeric { get; init; }
	public bool IsAscii { get; init; }
	public bool HasLines { get; init; }
	public bool AllowsLineBreaks { get; init; }
	public bool CanCancel { get; init; } = true;
	public bool IsInline { get; init; }
	public char LeftKey { get; init; }
	public char RightKey { get; init; }
	public TextLimits Limits { get; init; }

	public string Text { get; private set; } = string.Empty;
	public bool IsAccepted { get; private set; }

	public override bool IsCovering => !IsInline;

	public bool Allows( char value )
	{
		if ( value == '\n' )
			return AllowsLineBreaks;
		if ( IsNumeric )
			return char.IsAsciiDigit( value ) || value != '\0' && (value == LeftKey || value == RightKey);
		if ( char.IsControl( value ) || IsAscii && !char.IsAscii( value ) )
			return false;
		if ( (Limits & TextLimits.DownloadCode) != 0 && !char.IsAsciiLetterOrDigit( value ) )
			return false;

		TextLimits barrier = value switch
		{
			' ' => TextLimits.NoSpaces,
			'@' => TextLimits.NoAt | TextLimits.UserName,
			'%' => TextLimits.NoPercent | TextLimits.UserName,
			'/' => TextLimits.NoSlash,
			'\\' => TextLimits.NoBackslash | TextLimits.UserName,
			>= '0' and <= '9' => TextLimits.NoDigits,
			_ => TextLimits.None,
		};
		return (Limits & barrier) == 0;
	}

	public void Give( TextEdit edit ) => Interlocked.Exchange( ref _given, edit );

	public TextEdit TakeGiven() => Interlocked.Exchange( ref _given, null );

	public void Type( TextEdit edit ) => Interlocked.Exchange( ref _typed, edit );

	public TextEdit TakeTyped() => Interlocked.Exchange( ref _typed, null );

	public void Accept( string text )
	{
		Text = text.Length > MaxLength ? text[..MaxLength] : text;
		IsAccepted = true;
		Close();
	}

	public void Cancel() => Close();
}
