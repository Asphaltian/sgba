using System.IO;
using System.IO.Compression;

namespace Emulotl.Switch;

public static class SystemArchives
{
	private const ulong WordPatterns = 0x0100000000000806;
	private const ulong WordDictionaries = 0x0100000000000823;
	private const int PatternRegions = 16;
	private const int DictionaryRegions = 18;
	private const int EmptyDictionarySize = 0x100;

	private static readonly byte[] WordVersion = [0, 0, 0, 0x46];
	private static readonly byte[] EmptyPatterns = [0xFE, 0xFF];

	public static IFileContent Open( ulong id ) => id switch
	{
		WordPatterns => Pack( ListPatterns() ),
		WordDictionaries => Pack( ListDictionaries() ),
		_ => null,
	};

	private static MemoryFile Pack( IEnumerable<(string Name, byte[] Data)> files )
		=> new( FileTreeWriter.Write( files.OrderBy( file => file.Name, StringComparer.Ordinal ).Append( ("version.dat", WordVersion) ).ToList() ), null );

	private static IEnumerable<(string Name, byte[] Data)> ListPatterns()
		=> Regions( PatternRegions ).Select( region => ($"{region}.txt", EmptyPatterns) );

	private static IEnumerable<(string Name, byte[] Data)> ListDictionaries()
	{
		byte[] empty = Compress( new byte[EmptyDictionarySize] );
		foreach ( string region in Regions( DictionaryRegions ) )
		{
			yield return ($"ac_{region}_b1_nx", empty);
			yield return ($"ac_{region}_b2_nx", empty);
			yield return ($"ac_{region}_not_b_nx", empty);
		}

		yield return ("ac_similar_form_nx", empty);
		yield return ("table_similar_form_nx", empty);
	}

	private static IEnumerable<string> Regions( int count )
		=> Enumerable.Range( 0, count ).Select( region => region.ToString() ).Append( "common" );

	private static byte[] Compress( byte[] data )
	{
		using MemoryStream stream = new();
		using ( GZipStream packer = new( stream, CompressionLevel.Optimal, true ) )
			packer.Write( data );
		return stream.ToArray();
	}
}
