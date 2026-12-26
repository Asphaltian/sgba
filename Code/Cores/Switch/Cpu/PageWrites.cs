using System.Numerics;

namespace Emulotl.Switch;

public sealed class PageWrites
{
	private const int BlockBits = 6;
	private const int BlockWords = 1 << BlockBits;

	private readonly ulong[] _blocks = new ulong[GuestMemory.PageSize / sizeof( uint ) / BlockWords];

	public int Users { get; set; }
	public bool IsSeen { get; set; } = true;

	public void Add( int offset, int size )
	{
		int last = offset + size - 1 >> 2;
		for ( int word = offset >> 2; word <= last; word = (word | BlockWords - 1) + 1 )
			_blocks[word >> BlockBits] |= GetMask( word, last );
	}

	public void Take( int offset, int size, int index, List<int> words )
	{
		int first = offset >> 2;
		int last = offset + size - 1 >> 2;
		for ( int word = first; word <= last; word = (word | BlockWords - 1) + 1 )
		{
			ref ulong block = ref _blocks[word >> BlockBits];
			ulong written = block & GetMask( word, last );
			block ^= written;
			int start = index - first + (word & -BlockWords);
			for ( ; written != 0; written &= written - 1 )
				words.Add( start + BitOperations.TrailingZeroCount( written ) );
		}
	}

	private static ulong GetMask( int word, int last )
	{
		int skipped = word & BlockWords - 1;
		int count = Math.Min( last - word + 1, BlockWords - skipped );
		return ulong.MaxValue >> BlockWords - count << skipped;
	}
}
