using System.Buffers.Binary;
using System.Text;

namespace Emulotl.Switch;

public static class KeyboardData
{
	public const int MaxLength = 500;
	public const int SubmitOffset = 4;
	public const int SubmitLength = 8;
	public const int LeftKeyOffset = 0x16;
	public const int RightKeyOffset = 0x18;
	public const int LimitsOffset = 0x1C;

	private const uint Numeric = 1;
	private const uint Ascii = 2;

	public static bool IsNumeric( ReadOnlySpan<byte> data ) => ReadWord( data, 0 ) == Numeric;

	public static bool IsAscii( ReadOnlySpan<byte> data ) => ReadWord( data, 0 ) == Ascii;

	public static char ReadKey( ReadOnlySpan<byte> data, int offset ) => (char)BinaryPrimitives.ReadUInt16LittleEndian( data[offset..] );

	public static uint ReadWord( ReadOnlySpan<byte> data, int offset ) => BinaryPrimitives.ReadUInt32LittleEndian( data[offset..] );

	public static int ReadMinLength( ReadOnlySpan<byte> data, int offset ) => Math.Max( 0, (int)ReadWord( data, offset ) );

	public static int ReadMaxLength( ReadOnlySpan<byte> data, int offset )
	{
		int length = (int)ReadWord( data, offset );
		return length is > 0 and < MaxLength ? length : MaxLength;
	}

	public static string ReadLabel( ReadOnlySpan<byte> data, int offset, int length )
	{
		StringBuilder label = new();
		foreach ( char letter in ReadText( data, offset, length ) )
		{
			if ( !char.IsControl( letter ) )
				label.Append( letter );
		}

		return label.ToString();
	}

	public static string ReadText( ReadOnlySpan<byte> data, int offset, int length )
	{
		int end = Math.Min( data.Length, offset + length * sizeof( char ) );
		if ( offset < 0 || end <= offset )
			return string.Empty;

		string text = Encoding.Unicode.GetString( data[offset..end] );
		int terminator = text.IndexOf( '\0' );
		return terminator < 0 ? text : text[..terminator];
	}

	public static void WriteText( Span<byte> target, string text, Encoding encoding )
	{
		int length = text.Length;
		while ( encoding.GetByteCount( text.AsSpan( 0, length ) ) > target.Length )
			length--;
		encoding.GetBytes( text.AsSpan( 0, length ), target );
	}
}
