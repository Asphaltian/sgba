using System.Globalization;

namespace Emulotl.Switch;

public sealed class InterpreterTokens
{
	private readonly List<string> _tokens = new();
	private int _position;

	public InterpreterTokens( string text, int start )
	{
		for ( int i = start; i < text.Length; )
		{
			int end = FindEnd( text, i );
			if ( !char.IsWhiteSpace( text[i] ) )
				_tokens.Add( text[i..end] );
			i = end;
		}

		_tokens.Add( "" );
	}

	public string Current => _tokens[_position];
	public string Following => _tokens[_position + 1];
	public bool IsName => Current.Length > 0 && (char.IsLetter( Current[0] ) || Current[0] == '_');
	public bool IsNumber => Current.Length > 0 && char.IsDigit( Current[0] );

	private static int FindEnd( string text, int start )
	{
		int end = start + 1;
		if ( char.IsLetterOrDigit( text[start] ) || text[start] == '_' )
		{
			bool isNumber = char.IsDigit( text[start] );
			while ( end < text.Length && (char.IsLetterOrDigit( text[end] ) || text[end] == '_' || isNumber && text[end] == '.') )
				end++;
			return end;
		}

		return end < text.Length && IsPair( text[start], text[end] ) ? end + 1 : end;
	}

	private static bool IsPair( char first, char second )
		=> second == '=' ? first is '<' or '>' or '=' or '!' or '|' or '+' : first == second && (first is '<' or '>' or '&' or '|');

	public string Take() => _tokens[_position++];

	public bool TryTake( string token )
	{
		if ( Current != token )
			return false;

		_position++;
		return true;
	}

	public void Expect( string token )
	{
		if ( !TryTake( token ) )
			throw new NotSupportedException( $"{Current} instead of {token}" );
	}

	public (ScalarKind Kind, uint Bits) TakeNumber()
	{
		string text = Take();
		if ( text.StartsWith( "0x" ) )
			return (ScalarKind.Uint, uint.Parse( text.AsSpan( 2, text.Length - 3 ), NumberStyles.HexNumber, CultureInfo.InvariantCulture ));
		if ( text.Contains( '.' ) )
			return (ScalarKind.Float, BitConverter.SingleToUInt32Bits( float.Parse( text, CultureInfo.InvariantCulture ) ));
		return text.EndsWith( 'u' )
			? (ScalarKind.Uint, uint.Parse( text.AsSpan( 0, text.Length - 1 ), CultureInfo.InvariantCulture ))
			: (ScalarKind.Int, uint.Parse( text, CultureInfo.InvariantCulture ));
	}
}
