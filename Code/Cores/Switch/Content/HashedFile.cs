using System.Security.Cryptography;

namespace Emulotl.Switch;

public sealed class HashedFile( IFileContent data, IFileContent hashes, int blockSize, bool isPadded ) : ReadOnlyFile
{
	private const int BlocksPerCheck = 64;
	private const int HashSize = SHA256.HashSizeInBytes;

	private readonly byte[] _block = new byte[blockSize];
	private long _heldBlock = -1;

	public override long Length => data.Length;

	public override int Read( long offset, Span<byte> target )
	{
		int total = (int)Math.Clamp( Length - offset, 0, target.Length );
		for ( int at = 0; at < total; )
		{
			long block = Math.DivRem( offset + at, blockSize, out long skip );
			Span<byte> left = target[at..total];
			if ( skip == 0 && left.Length >= blockSize )
			{
				Span<byte> blocks = left[..(Math.Min( left.Length / blockSize, BlocksPerCheck ) * blockSize)];
				data.Read( offset + at, blocks );
				Check( block, blocks );
				at += blocks.Length;
				continue;
			}

			at += ReadPart( block, (int)skip, left );
		}

		return total;
	}

	private int ReadPart( long block, int skip, Span<byte> target )
	{
		lock ( _block )
		{
			int size = (int)Math.Min( blockSize, Length - block * blockSize );
			if ( _heldBlock != block )
			{
				_heldBlock = -1;
				_block.AsSpan( size ).Clear();
				data.Read( block * blockSize, _block.AsSpan( 0, size ) );
				Check( block, _block.AsSpan( 0, isPadded ? blockSize : size ) );
				_heldBlock = block;
			}

			int count = Math.Min( size - skip, target.Length );
			_block.AsSpan( skip, count ).CopyTo( target );
			return count;
		}
	}

	private void Check( long first, ReadOnlySpan<byte> blocks )
	{
		Span<byte> expected = stackalloc byte[BlocksPerCheck * HashSize];
		Span<byte> actual = stackalloc byte[HashSize];
		hashes.Read( first * HashSize, expected[..((blocks.Length + blockSize - 1) / blockSize * HashSize)] );
		for ( int i = 0; blocks.Length > 0; i++ )
		{
			int size = Math.Min( blockSize, blocks.Length );
			SHA256.HashData( blocks[..size], actual );
			if ( !actual.SequenceEqual( expected.Slice( i * HashSize, HashSize ) ) )
				throw new RomException( "#error.corrupt", $"The game's file is damaged at block 0x{first + i:X}" );
			blocks = blocks[size..];
		}
	}
}
