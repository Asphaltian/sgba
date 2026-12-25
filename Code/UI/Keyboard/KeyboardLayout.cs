namespace Emulotl;

public sealed class KeyboardLayout
{
	private const int LetterRows = 4;
	private const int LetterColumns = 11;
	private const string Digits = "123456789";

	public static KeyboardLayout Lower { get; } = CreateLetters( "1234567890-qwertyuiop/asdfghjkl:'zxcvbnm,.?!" );
	public static KeyboardLayout Upper { get; } = CreateLetters( "#[]$%^&*()_QWERTYUIOP@ASDFGHJKL;\"ZXCVBNM<>+=" );
	public static KeyboardLayout Symbols { get; } = CreateLetters( "1234567890-!@#$%^&*()_~`=\\+{}|[]\0<>;:\"',.?/\0" );

	public KeyboardKey[] Keys { get; private init; }
	public int Rows { get; private init; }
	public int Columns { get; private init; }
	public bool IsNumeric { get; private init; }

	public static KeyboardLayout CreateNumbers( char left, char right )
	{
		List<KeyboardKey> keys = new();
		for ( int i = 0; i < Digits.Length; i++ )
			keys.Add( new KeyboardKey( KeyFunction.Type, Digits[i], i / 3, i % 3 ) );
		keys.Add( new KeyboardKey( KeyFunction.Type, left, 3, 0 ) );
		keys.Add( new KeyboardKey( KeyFunction.Type, '0', 3, 1 ) );
		keys.Add( new KeyboardKey( KeyFunction.Type, right, 3, 2 ) );
		keys.Add( new KeyboardKey( KeyFunction.Erase, '\0', 0, 3 ) );
		keys.Add( new KeyboardKey( KeyFunction.Submit, '\0', 1, 3, Rows: 3 ) );
		return new KeyboardLayout { Keys = [.. keys], Rows = 4, Columns = 4, IsNumeric = true };
	}

	private static KeyboardLayout CreateLetters( string letters )
	{
		List<KeyboardKey> keys = new();
		for ( int i = 0; i < letters.Length; i++ )
			keys.Add( new KeyboardKey( KeyFunction.Type, letters[i], i / LetterColumns, i % LetterColumns ) );
		keys.Add( new KeyboardKey( KeyFunction.Shift, '\0', LetterRows, 0 ) );
		keys.Add( new KeyboardKey( KeyFunction.Symbols, '\0', LetterRows, 1 ) );
		keys.Add( new KeyboardKey( KeyFunction.Space, ' ', LetterRows, 2, Columns: LetterColumns - 2 ) );
		keys.Add( new KeyboardKey( KeyFunction.Erase, '\0', 0, LetterColumns ) );
		keys.Add( new KeyboardKey( KeyFunction.LineBreak, '\n', 1, LetterColumns, Rows: 2 ) );
		keys.Add( new KeyboardKey( KeyFunction.Submit, '\0', 3, LetterColumns, Rows: 2 ) );
		return new KeyboardLayout { Keys = [.. keys], Rows = LetterRows + 1, Columns = LetterColumns + 1 };
	}

	public int Find( int row, int column )
	{
		for ( int i = 0; i < Keys.Length; i++ )
		{
			if ( Keys[i].Covers( row, column ) )
				return i;
		}

		return -1;
	}
}
