namespace Emulotl.Switch;

public enum VertexKind : byte
{
	None,
	SignedNormal,
	UnsignedNormal,
	Signed,
	Unsigned,
	UnsignedScaled,
	SignedScaled,
	Float,
}

public readonly record struct VertexFormat( int Buffer, int Offset, VertexKind Kind, int Components, int Bits, bool IsSmallFloat )
{
	public const uint Disabled = Vector << 21 | ConstantFlag;

	private const uint ConstantFlag = 0x40;
	private const uint Vector = 0x01;
	private const int PackedTen = 10;
	private const int PackedEleven = 11;

	public static bool TryDecode( uint attribute, out VertexFormat format )
	{
		(int components, int bits) = (attribute >> 21 & 0x3F) switch
		{
			0x01 => (4, 32),
			0x02 => (3, 32),
			0x03 => (4, 16),
			0x04 => (2, 32),
			0x05 => (3, 16),
			0x0A or 0x2F => (4, 8),
			0x0F => (2, 16),
			0x12 => (1, 32),
			0x13 or 0x33 => (3, 8),
			0x18 or 0x32 => (2, 8),
			0x1B => (1, 16),
			0x1D or 0x34 => (1, 8),
			0x30 => (4, PackedTen),
			0x31 => (3, PackedEleven),
			_ => (0, 0),
		};

		format = new VertexFormat( (int)(attribute & 0xF), (int)(attribute >> 7 & 0x3FFF), (VertexKind)(attribute >> 27 & 7), components, bits, bits == PackedEleven );
		return components > 0 && format.Kind != VertexKind.None && !IsConstant( attribute );
	}

	public static bool IsConstant( uint attribute ) => (attribute & ConstantFlag) != 0;

	public int GetWidth( int component ) => Bits switch
	{
		PackedTen => component == 3 ? 2 : PackedTen,
		PackedEleven => component == 2 ? PackedTen : PackedEleven,
		_ => Bits,
	};

	public int GetStart( int component ) => component * (Bits == PackedEleven ? PackedEleven : Bits);

	public bool IsInteger => Kind is VertexKind.Signed or VertexKind.Unsigned;
}
