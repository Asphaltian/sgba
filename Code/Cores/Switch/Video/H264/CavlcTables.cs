using System.IO;
using System.Numerics;

namespace Emulotl.Switch;

public static class CavlcTables
{
	private const int SuffixBits = 3;
	private const int TableSize = 17 << SuffixBits;

	private static readonly byte[][] TokenLengths =
	[
		[1, 0, 0, 0, 6, 2, 0, 0, 8, 6, 3, 0, 9, 8, 7, 5, 10, 9, 8, 6, 11, 10, 9, 7, 13, 11, 10, 8, 13, 13, 11, 9, 13, 13, 13, 10, 14, 14, 13, 11, 14, 14, 14, 13, 15, 15, 14, 14, 15, 15, 15, 14, 16, 15, 15, 15, 16, 16, 16, 15, 16, 16, 16, 16, 16, 16, 16, 16],
		[2, 0, 0, 0, 6, 2, 0, 0, 6, 5, 3, 0, 7, 6, 6, 4, 8, 6, 6, 4, 8, 7, 7, 5, 9, 8, 8, 6, 11, 9, 9, 6, 11, 11, 11, 7, 12, 11, 11, 9, 12, 12, 12, 11, 12, 12, 12, 11, 13, 13, 13, 12, 13, 13, 13, 13, 13, 14, 13, 13, 14, 14, 14, 13, 14, 14, 14, 14],
		[4, 0, 0, 0, 6, 4, 0, 0, 6, 5, 4, 0, 6, 5, 5, 4, 7, 5, 5, 4, 7, 5, 5, 4, 7, 6, 6, 4, 7, 6, 6, 4, 8, 7, 7, 5, 8, 8, 7, 6, 9, 8, 8, 7, 9, 9, 8, 8, 9, 9, 9, 8, 10, 9, 9, 9, 10, 10, 10, 10, 10, 10, 10, 10, 10, 10, 10, 10],
		[2, 0, 0, 0, 6, 1, 0, 0, 6, 6, 3, 0, 6, 7, 7, 6, 6, 8, 8, 7],
	];

	private static readonly byte[][] TokenCodes =
	[
		[1, 0, 0, 0, 5, 1, 0, 0, 7, 4, 1, 0, 7, 6, 5, 3, 7, 6, 5, 3, 7, 6, 5, 4, 15, 6, 5, 4, 11, 14, 5, 4, 8, 10, 13, 4, 15, 14, 9, 4, 11, 10, 13, 12, 15, 14, 9, 12, 11, 10, 13, 8, 15, 1, 9, 12, 11, 14, 13, 8, 7, 10, 9, 12, 4, 6, 5, 8],
		[3, 0, 0, 0, 11, 2, 0, 0, 7, 7, 3, 0, 7, 10, 9, 5, 7, 6, 5, 4, 4, 6, 5, 6, 7, 6, 5, 8, 15, 6, 5, 4, 11, 14, 13, 4, 15, 10, 9, 4, 11, 14, 13, 12, 8, 10, 9, 8, 15, 14, 13, 12, 11, 10, 9, 12, 7, 11, 6, 8, 9, 8, 10, 1, 7, 6, 5, 4],
		[15, 0, 0, 0, 15, 14, 0, 0, 11, 15, 13, 0, 8, 12, 14, 12, 15, 10, 11, 11, 11, 8, 9, 10, 9, 14, 13, 9, 8, 10, 9, 8, 15, 14, 13, 13, 11, 14, 10, 12, 15, 10, 13, 12, 11, 14, 9, 12, 8, 10, 13, 8, 13, 7, 9, 12, 9, 12, 11, 10, 5, 8, 7, 6, 1, 4, 3, 2],
		[1, 0, 0, 0, 7, 1, 0, 0, 4, 6, 1, 0, 3, 3, 2, 5, 2, 3, 2, 0],
	];

	private static readonly byte[][] ZeroLengths =
	[
		[1, 3, 3, 4, 4, 5, 5, 6, 6, 7, 7, 8, 8, 9, 9, 9],
		[3, 3, 3, 3, 3, 4, 4, 4, 4, 5, 5, 6, 6, 6, 6],
		[4, 3, 3, 3, 4, 4, 3, 3, 4, 5, 5, 6, 5, 6],
		[5, 3, 4, 4, 3, 3, 3, 4, 3, 4, 5, 5, 5],
		[4, 4, 4, 3, 3, 3, 3, 3, 4, 5, 4, 5],
		[6, 5, 3, 3, 3, 3, 3, 3, 4, 3, 6],
		[6, 5, 3, 3, 3, 2, 3, 4, 3, 6],
		[6, 4, 5, 3, 2, 2, 3, 3, 6],
		[6, 6, 4, 2, 2, 3, 2, 5],
		[5, 5, 3, 2, 2, 2, 4],
		[4, 4, 3, 3, 1, 3],
		[4, 4, 2, 1, 3],
		[3, 3, 1, 2],
		[2, 2, 1],
		[1, 1],
	];

	private static readonly byte[][] ZeroCodes =
	[
		[1, 3, 2, 3, 2, 3, 2, 3, 2, 3, 2, 3, 2, 3, 2, 1],
		[7, 6, 5, 4, 3, 5, 4, 3, 2, 3, 2, 3, 2, 1, 0],
		[5, 7, 6, 5, 4, 3, 4, 3, 2, 3, 2, 1, 1, 0],
		[3, 7, 5, 4, 6, 5, 4, 3, 3, 2, 2, 1, 0],
		[5, 4, 3, 7, 6, 5, 4, 3, 2, 1, 1, 0],
		[1, 1, 7, 6, 5, 4, 3, 2, 1, 1, 0],
		[1, 1, 5, 4, 3, 3, 2, 1, 1, 0],
		[1, 1, 1, 3, 3, 2, 2, 1, 0],
		[1, 0, 1, 3, 2, 1, 1, 1],
		[1, 0, 1, 3, 2, 1, 1],
		[0, 1, 1, 2, 1, 3],
		[0, 1, 1, 1, 1],
		[0, 1, 1, 1],
		[0, 1, 1],
		[0, 1],
	];

	private static readonly byte[][] ChromaZeroLengths = [[1, 2, 3, 3], [1, 2, 2], [1, 1]];
	private static readonly byte[][] ChromaZeroCodes = [[1, 1, 1, 0], [1, 1, 0], [1, 0]];
	private static readonly byte[][] RunLengths = [[1, 1], [1, 2, 2], [2, 2, 2, 2], [2, 2, 2, 3, 3], [2, 2, 3, 3, 3, 3], [2, 3, 3, 3, 3, 3, 3], [3, 3, 3, 3, 3, 3, 3, 4, 5, 6, 7, 8, 9, 10, 11]];
	private static readonly byte[][] RunCodes = [[1, 0], [1, 1, 0], [3, 2, 1, 0], [3, 2, 1, 1, 0], [3, 2, 3, 2, 1, 0], [3, 0, 1, 3, 2, 5, 4], [7, 6, 5, 4, 3, 2, 1, 1, 1, 1, 1, 1, 1, 1, 1]];

	public static readonly ushort[][] Tokens = Build( TokenLengths, TokenCodes );
	public static readonly ushort[][] Zeros = Build( ZeroLengths, ZeroCodes );
	public static readonly ushort[][] ChromaZeros = Build( ChromaZeroLengths, ChromaZeroCodes );
	public static readonly ushort[][] Runs = Build( RunLengths, RunCodes );

	public static readonly byte[] IntraPatterns =
	[
		47, 31, 15, 0, 23, 27, 29, 30, 7, 11, 13, 14, 39, 43, 45, 46, 16, 3, 5, 10, 12, 19, 21, 26,
		28, 35, 37, 42, 44, 1, 2, 4, 8, 17, 18, 20, 24, 6, 9, 22, 25, 32, 33, 34, 36, 40, 38, 41,
	];

	public static readonly byte[] InterPatterns =
	[
		0, 16, 1, 2, 4, 8, 32, 3, 5, 10, 12, 15, 47, 7, 11, 13, 14, 6, 9, 31, 35, 37, 42, 44,
		33, 34, 36, 40, 39, 43, 45, 46, 17, 18, 20, 24, 19, 21, 26, 28, 23, 27, 29, 30, 22, 25, 38, 41,
	];

	public static readonly byte[] IntraLumaPatterns = [15, 0, 7, 11, 13, 14, 3, 5, 10, 12, 1, 2, 4, 8, 6, 9];
	public static readonly byte[] InterLumaPatterns = [0, 1, 2, 4, 8, 3, 5, 10, 12, 15, 7, 11, 13, 14, 6, 9];

	public static int Read( BitReader reader, ushort[] table )
	{
		uint bits = reader.Peek();
		int zeros = Math.Min( BitOperations.LeadingZeroCount( bits ), 16 );
		int entry = table[zeros << SuffixBits | (int)(bits << zeros << 1 >> 32 - SuffixBits)];
		if ( entry == 0 )
			throw new InvalidDataException( "Invalid code in the slice" );
		reader.Position += entry & 31;
		return entry >> 5;
	}

	private static ushort[][] Build( byte[][] lengths, byte[][] codes )
	{
		ushort[][] tables = new ushort[lengths.Length][];
		for ( int i = 0; i < tables.Length; i++ )
			tables[i] = Build( lengths[i], codes[i] );
		return tables;
	}

	private static ushort[] Build( byte[] lengths, byte[] codes )
	{
		ushort[] table = new ushort[TableSize];
		for ( int symbol = 0; symbol < lengths.Length; symbol++ )
		{
			int length = lengths[symbol];
			if ( length == 0 )
				continue;

			ushort entry = (ushort)(symbol << 5 | length);
			if ( codes[symbol] == 0 )
			{
				for ( int zeros = length; zeros <= 16; zeros++ )
					Array.Fill( table, entry, zeros << SuffixBits, 1 << SuffixBits );
				continue;
			}

			int leading = length - (32 - BitOperations.LeadingZeroCount( codes[symbol] ));
			int suffixBits = length - leading - 1;
			int first = (codes[symbol] & (1 << suffixBits) - 1) << SuffixBits - suffixBits;
			Array.Fill( table, entry, leading << SuffixBits | first, 1 << SuffixBits - suffixBits );
		}

		return table;
	}
}
