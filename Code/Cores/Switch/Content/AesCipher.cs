using System.Buffers.Binary;
using System.Numerics;

namespace Emulotl.Switch;

public sealed class AesCipher
{
	public const int BlockSize = 16;

	private const int Rounds = 10;
	private const int KeyWords = 4;
	private const int SectorSize = 0x200;

	private static readonly byte[] Box = new byte[256];
	private static readonly byte[] InverseBox = new byte[256];
	private static readonly uint[] Forward = new uint[256];
	private static readonly uint[] Backward = new uint[256];

	private readonly uint[] _encryption = new uint[(Rounds + 1) * KeyWords];
	private readonly uint[] _decryption = new uint[(Rounds + 1) * KeyWords];

	static AesCipher()
	{
		for ( int i = 0; i < 256; i++ )
		{
			byte value = Aes.Substitute( (byte)i );
			Box[i] = value;
			InverseBox[value] = (byte)i;
		}

		for ( int i = 0; i < 256; i++ )
		{
			byte value = Box[i];
			Forward[i] = (uint)(Multiply( value, 2 ) << 24 | value << 16 | value << 8 | Multiply( value, 3 ));
			value = InverseBox[i];
			Backward[i] = (uint)(Multiply( value, 14 ) << 24 | Multiply( value, 9 ) << 16 | Multiply( value, 13 ) << 8 | Multiply( value, 11 ));
		}
	}

	public AesCipher( ReadOnlySpan<byte> key )
	{
		uint constant = 1;
		for ( int i = 0; i < KeyWords; i++ )
			_encryption[i] = BinaryPrimitives.ReadUInt32BigEndian( key[(i * 4)..] );
		for ( int i = KeyWords; i < _encryption.Length; i++ )
		{
			uint word = _encryption[i - 1];
			if ( i % KeyWords == 0 )
			{
				word = Substitute( BitOperations.RotateLeft( word, 8 ) ) ^ constant << 24;
				constant = (uint)Multiply( (byte)constant, 2 );
			}

			_encryption[i] = _encryption[i - KeyWords] ^ word;
		}

		for ( int round = 0; round <= Rounds; round++ )
		{
			for ( int i = 0; i < KeyWords; i++ )
			{
				uint word = _encryption[(Rounds - round) * KeyWords + i];
				_decryption[round * KeyWords + i] = round is 0 or Rounds ? word : Unmix( word );
			}
		}
	}

	public void Encrypt( Span<byte> block )
	{
		uint a = BinaryPrimitives.ReadUInt32BigEndian( block );
		uint b = BinaryPrimitives.ReadUInt32BigEndian( block[4..] );
		uint c = BinaryPrimitives.ReadUInt32BigEndian( block[8..] );
		uint d = BinaryPrimitives.ReadUInt32BigEndian( block[12..] );
		Encrypt( ref a, ref b, ref c, ref d );
		BinaryPrimitives.WriteUInt32BigEndian( block, a );
		BinaryPrimitives.WriteUInt32BigEndian( block[4..], b );
		BinaryPrimitives.WriteUInt32BigEndian( block[8..], c );
		BinaryPrimitives.WriteUInt32BigEndian( block[12..], d );
	}

	public void Decrypt( Span<byte> block )
	{
		uint[] keys = _decryption;
		uint a = BinaryPrimitives.ReadUInt32BigEndian( block ) ^ keys[0];
		uint b = BinaryPrimitives.ReadUInt32BigEndian( block[4..] ) ^ keys[1];
		uint c = BinaryPrimitives.ReadUInt32BigEndian( block[8..] ) ^ keys[2];
		uint d = BinaryPrimitives.ReadUInt32BigEndian( block[12..] ) ^ keys[3];
		for ( int i = KeyWords; i < Rounds * KeyWords; i += KeyWords )
		{
			uint nextA = Combine( Backward, a, d, c, b ) ^ keys[i];
			uint nextB = Combine( Backward, b, a, d, c ) ^ keys[i + 1];
			uint nextC = Combine( Backward, c, b, a, d ) ^ keys[i + 2];
			d = Combine( Backward, d, c, b, a ) ^ keys[i + 3];
			(a, b, c) = (nextA, nextB, nextC);
		}

		BinaryPrimitives.WriteUInt32BigEndian( block, Finish( InverseBox, a, d, c, b ) ^ keys[^4] );
		BinaryPrimitives.WriteUInt32BigEndian( block[4..], Finish( InverseBox, b, a, d, c ) ^ keys[^3] );
		BinaryPrimitives.WriteUInt32BigEndian( block[8..], Finish( InverseBox, c, b, a, d ) ^ keys[^2] );
		BinaryPrimitives.WriteUInt32BigEndian( block[12..], Finish( InverseBox, d, c, b, a ) ^ keys[^1] );
	}

	public void ApplyCounter( Span<byte> data, ulong nonce, long offset )
	{
		uint a = (uint)(nonce >> 32);
		uint b = (uint)nonce;
		ulong counter = (ulong)offset / BlockSize;
		int skip = (int)(offset % BlockSize);
		Span<byte> pad = stackalloc byte[BlockSize];
		for ( int at = 0; at < data.Length; counter++ )
		{
			uint w = a;
			uint x = b;
			uint y = (uint)(counter >> 32);
			uint z = (uint)counter;
			Encrypt( ref w, ref x, ref y, ref z );
			ulong first = BinaryPrimitives.ReverseEndianness( (ulong)w << 32 | x );
			ulong second = BinaryPrimitives.ReverseEndianness( (ulong)y << 32 | z );
			Span<byte> rest = data[at..];
			if ( skip == 0 && rest.Length >= BlockSize )
			{
				BinaryPrimitives.WriteUInt64LittleEndian( rest, BinaryPrimitives.ReadUInt64LittleEndian( rest ) ^ first );
				BinaryPrimitives.WriteUInt64LittleEndian( rest[8..], BinaryPrimitives.ReadUInt64LittleEndian( rest[8..] ) ^ second );
				at += BlockSize;
				continue;
			}

			BinaryPrimitives.WriteUInt64LittleEndian( pad, first );
			BinaryPrimitives.WriteUInt64LittleEndian( pad[8..], second );
			for ( ; skip < BlockSize && at < data.Length; skip++, at++ )
				data[at] ^= pad[skip];
			skip = 0;
		}
	}

	public static void DecryptSectors( AesCipher data, AesCipher tweak, Span<byte> target )
	{
		Span<byte> mask = stackalloc byte[BlockSize];
		for ( int at = 0; at < target.Length; at += BlockSize )
		{
			if ( at % SectorSize == 0 )
			{
				mask.Clear();
				BinaryPrimitives.WriteInt32BigEndian( mask[12..], at / SectorSize );
				tweak.Encrypt( mask );
			}

			Span<byte> block = target.Slice( at, BlockSize );
			Apply( block, mask );
			data.Decrypt( block );
			Apply( block, mask );
			ulong low = BinaryPrimitives.ReadUInt64LittleEndian( mask );
			ulong high = BinaryPrimitives.ReadUInt64LittleEndian( mask[8..] );
			BinaryPrimitives.WriteUInt64LittleEndian( mask, low << 1 ^ (high >> 63) * 0x87 );
			BinaryPrimitives.WriteUInt64LittleEndian( mask[8..], high << 1 | low >> 63 );
		}
	}

	private static void Apply( Span<byte> block, ReadOnlySpan<byte> mask )
	{
		for ( int i = 0; i < BlockSize; i++ )
			block[i] ^= mask[i];
	}

	private void Encrypt( ref uint a, ref uint b, ref uint c, ref uint d )
	{
		uint[] keys = _encryption;
		a ^= keys[0];
		b ^= keys[1];
		c ^= keys[2];
		d ^= keys[3];
		for ( int i = KeyWords; i < Rounds * KeyWords; i += KeyWords )
		{
			uint nextA = Combine( Forward, a, b, c, d ) ^ keys[i];
			uint nextB = Combine( Forward, b, c, d, a ) ^ keys[i + 1];
			uint nextC = Combine( Forward, c, d, a, b ) ^ keys[i + 2];
			d = Combine( Forward, d, a, b, c ) ^ keys[i + 3];
			(a, b, c) = (nextA, nextB, nextC);
		}

		uint lastA = Finish( Box, a, b, c, d ) ^ keys[^4];
		uint lastB = Finish( Box, b, c, d, a ) ^ keys[^3];
		uint lastC = Finish( Box, c, d, a, b ) ^ keys[^2];
		d = Finish( Box, d, a, b, c ) ^ keys[^1];
		(a, b, c) = (lastA, lastB, lastC);
	}

	private static uint Combine( uint[] table, uint a, uint b, uint c, uint d )
		=> table[a >> 24]
			^ BitOperations.RotateRight( table[(byte)(b >> 16)], 8 )
			^ BitOperations.RotateRight( table[(byte)(c >> 8)], 16 )
			^ BitOperations.RotateRight( table[(byte)d], 24 );

	private static uint Finish( byte[] box, uint a, uint b, uint c, uint d )
		=> (uint)(box[a >> 24] << 24 | box[(byte)(b >> 16)] << 16 | box[(byte)(c >> 8)] << 8 | box[(byte)d]);

	private static uint Substitute( uint word ) => Finish( Box, word, word, word, word );

	private static uint Unmix( uint word )
	{
		word = Substitute( word );
		return Combine( Backward, word, word, word, word );
	}

	private static int Multiply( int value, int factor )
	{
		int result = 0;
		for ( ; factor != 0; factor >>= 1 )
		{
			if ( (factor & 1) != 0 )
				result ^= value;
			value = value << 1 ^ (value >> 7) * 0x11B;
		}

		return result;
	}
}
