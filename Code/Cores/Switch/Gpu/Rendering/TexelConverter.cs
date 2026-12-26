using System.Buffers.Binary;

namespace Emulotl.Switch;

public static class TexelConverter
{
	private const float DepthScale = 1f / 0xFFFFFF;

	public static void Convert( in TextureFormat format, ReadOnlySpan<byte> source, int width, int height, Span<byte> target )
	{
		if ( format.Conversion is TexelConversion.SignedBlock or TexelConversion.SignedBlockPair )
		{
			ConvertBlocks( format, source, width, height, target );
			return;
		}

		if ( format.Conversion == TexelConversion.SignedWideBlock )
		{
			ConvertWideBlocks( source, width, height, target );
			return;
		}

		if ( format.Conversion == TexelConversion.Astc )
		{
			ConvertAstc( format, source, width, height, target );
			return;
		}

		int size = format.BlockSize;
		int hostSize = format.HostBlockSize;
		for ( int i = 0; i < width * height; i++ )
			ConvertTexel( format, source.Slice( i * size, size ), target.Slice( i * hostSize, hostSize ) );
	}

	private static void ConvertTexel( in TextureFormat format, ReadOnlySpan<byte> source, Span<byte> target )
	{
		switch ( format.Conversion )
		{
			case TexelConversion.Green6:
			{
				int value = BinaryPrimitives.ReadUInt16LittleEndian( source );
				Set( target, Widen5( value ), Widen6( value >> 5 ), Widen5( value >> 11 ), 255 );
				break;
			}
			case TexelConversion.Alpha1:
			{
				int value = BinaryPrimitives.ReadUInt16LittleEndian( source );
				Set( target, Widen5( value ), Widen5( value >> 5 ), Widen5( value >> 10 ), value >> 15 != 0 ? 255 : 0 );
				break;
			}
			case TexelConversion.Alpha1First:
			{
				int value = BinaryPrimitives.ReadUInt16LittleEndian( source );
				Set( target, (value & 1) != 0 ? 255 : 0, Widen5( value >> 1 ), Widen5( value >> 6 ), Widen5( value >> 11 ) );
				break;
			}
			case TexelConversion.Nibbles:
				Set( target, (source[0] & 15) * 17, (source[0] >> 4) * 17, (source[1] & 15) * 17, (source[1] >> 4) * 17 );
				break;
			case TexelConversion.NibblePair:
				Set( target, (source[0] & 15) * 17, (source[0] >> 4) * 17, 0, 255 );
				break;
			case TexelConversion.SignedBytes:
				for ( int i = 0; i < 4; i++ )
					SetHalf( target, i, i < format.Components ? Math.Max( (sbyte)source[i] / 127f, -1f ) : i == 3 ? 1f : 0f );
				break;
			case TexelConversion.SignedShorts:
				for ( int i = 0; i < 4; i++ )
					SetHalf( target, i, i < format.Components ? Math.Max( BinaryPrimitives.ReadInt16LittleEndian( source[(i * 2)..] ) / 32767f, -1f ) : i == 3 ? 1f : 0f );
				break;
			case TexelConversion.SharedExponent:
			{
				uint value = BinaryPrimitives.ReadUInt32LittleEndian( source );
				float scale = MathF.Pow( 2f, (int)(value >> 27) - 24 );
				SetHalf( target, 0, (value & 0x1FF) * scale );
				SetHalf( target, 1, (value >> 9 & 0x1FF) * scale );
				SetHalf( target, 2, (value >> 18 & 0x1FF) * scale );
				SetHalf( target, 3, 1f );
				break;
			}
			case TexelConversion.WideRgb:
				source.CopyTo( target );
				BinaryPrimitives.WriteSingleLittleEndian( target[12..], 1f );
				break;
			case TexelConversion.DepthLow:
				BinaryPrimitives.WriteSingleLittleEndian( target, (BinaryPrimitives.ReadUInt32LittleEndian( source ) & 0xFFFFFF) * DepthScale );
				break;
			case TexelConversion.DepthHigh:
				BinaryPrimitives.WriteSingleLittleEndian( target, (BinaryPrimitives.ReadUInt32LittleEndian( source ) >> 8) * DepthScale );
				break;
			case TexelConversion.DepthPair:
				source[..4].CopyTo( target );
				break;
			case TexelConversion.Integers:
				for ( int i = 0; i < format.Components; i++ )
					BinaryPrimitives.WriteInt32LittleEndian( target[(i * sizeof( int ))..], ReadInteger( format, source, i ) );
				break;
			case TexelConversion.PackedIntegers:
			{
				uint value = BinaryPrimitives.ReadUInt32LittleEndian( source );
				for ( int i = 0; i < 4; i++ )
					BinaryPrimitives.WriteUInt32LittleEndian( target[(i * sizeof( uint ))..], value >> i * 10 & 0x3FF );
				break;
			}
		}
	}

	private static int ReadInteger( in TextureFormat format, ReadOnlySpan<byte> source, int component )
	{
		if ( format.BlockSize == format.Components )
			return format.IsSigned ? (sbyte)source[component] : source[component];

		ushort value = BinaryPrimitives.ReadUInt16LittleEndian( source[(component * sizeof( ushort ))..] );
		return format.IsSigned ? (short)value : value;
	}

	private static void ConvertWideBlocks( ReadOnlySpan<byte> source, int width, int height, Span<byte> target )
	{
		Span<ulong> texels = stackalloc ulong[Bc6Decoder.TexelCount];
		for ( int top = 0; top < height; top += Bc6Decoder.BlockWidth )
		{
			for ( int left = 0; left < width; left += Bc6Decoder.BlockWidth )
			{
				Bc6Decoder.DecodeSigned( source, texels );
				source = source[Bc6Decoder.BlockSize..];
				for ( int i = 0; i < texels.Length; i++ )
				{
					int x = left + i % Bc6Decoder.BlockWidth;
					int y = top + i / Bc6Decoder.BlockWidth;
					if ( x < width && y < height )
						BinaryPrimitives.WriteUInt64LittleEndian( target[((y * width + x) * sizeof( ulong ))..], texels[i] );
				}
			}
		}
	}

	private static void ConvertAstc( in TextureFormat format, ReadOnlySpan<byte> source, int width, int height, Span<byte> target )
	{
		Span<uint> texels = stackalloc uint[AstcDecoder.LargestBlock];
		for ( int top = 0; top < height; top += format.BlockHeight )
		{
			int rows = Math.Min( format.BlockHeight, height - top );
			for ( int left = 0; left < width; left += format.BlockWidth )
			{
				AstcDecoder.Decode( source, format.BlockWidth, format.BlockHeight, texels );
				source = source[AstcDecoder.BlockSize..];
				int columns = Math.Min( format.BlockWidth, width - left );
				for ( int y = 0; y < rows; y++ )
				{
					Span<byte> row = target.Slice( ((top + y) * width + left) * sizeof( uint ), columns * sizeof( uint ) );
					for ( int x = 0; x < columns; x++ )
						BinaryPrimitives.WriteUInt32LittleEndian( row[(x * sizeof( uint ))..], texels[y * format.BlockWidth + x] );
				}
			}
		}
	}

	private static void ConvertBlocks( in TextureFormat format, ReadOnlySpan<byte> source, int width, int height, Span<byte> target )
	{
		Span<float> red = stackalloc float[16];
		Span<float> green = stackalloc float[16];
		bool isPair = format.Conversion == TexelConversion.SignedBlockPair;
		int at = 0;
		for ( int top = 0; top < height; top += 4 )
		{
			for ( int left = 0; left < width; left += 4, at += format.BlockSize )
			{
				DecodeSigned( source[at..], red );
				if ( isPair )
					DecodeSigned( source[(at + 8)..], green );
				for ( int i = 0; i < 16; i++ )
				{
					int x = left + (i & 3);
					int y = top + (i >> 2);
					if ( x >= width || y >= height )
						continue;

					Span<byte> texel = target.Slice( (y * width + x) * 8, 8 );
					SetHalf( texel, 0, red[i] );
					SetHalf( texel, 1, isPair ? green[i] : 0f );
					SetHalf( texel, 2, 0f );
					SetHalf( texel, 3, 1f );
				}
			}
		}
	}

	private static void DecodeSigned( ReadOnlySpan<byte> block, Span<float> values )
	{
		Span<float> steps = stackalloc float[8];
		float first = Math.Max( (sbyte)block[0] / 127f, -1f );
		float second = Math.Max( (sbyte)block[1] / 127f, -1f );
		steps[0] = first;
		steps[1] = second;
		if ( (sbyte)block[0] > (sbyte)block[1] )
		{
			for ( int i = 1; i < 7; i++ )
				steps[i + 1] = ((7 - i) * first + i * second) / 7f;
		}
		else
		{
			for ( int i = 1; i < 5; i++ )
				steps[i + 1] = ((5 - i) * first + i * second) / 5f;
			steps[6] = -1f;
			steps[7] = 1f;
		}

		ulong indices = BinaryPrimitives.ReadUInt64LittleEndian( block ) >> 16;
		for ( int i = 0; i < 16; i++ )
			values[i] = steps[(int)(indices >> i * 3 & 7)];
	}

	private static int Widen5( int value ) => ((value & 31) * 255 + 15) / 31;

	private static int Widen6( int value ) => ((value & 63) * 255 + 31) / 63;

	private static void Set( Span<byte> target, int red, int green, int blue, int alpha )
	{
		target[0] = (byte)red;
		target[1] = (byte)green;
		target[2] = (byte)blue;
		target[3] = (byte)alpha;
	}

	private static void SetHalf( Span<byte> target, int index, float value ) => BinaryPrimitives.WriteHalfLittleEndian( target[(index * 2)..], (Half)value );
}
