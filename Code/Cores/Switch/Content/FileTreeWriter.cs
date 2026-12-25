using System.IO;
using System.Numerics;
using System.Text;

namespace Emulotl.Switch;

public static class FileTreeWriter
{
	private const int HeaderSize = 0x50;
	private const int DataStart = 0x200;
	private const int DataAlignment = 16;
	private const int NameAlignment = 4;
	private const int FileSize = 0x20;
	private const int MinimumBuckets = 3;
	private const int Root = 0;
	private const int None = -1;
	private const uint HashSeed = 123456789;

	public static byte[] Write( IReadOnlyList<(string Name, byte[] Data)> files )
	{
		using MemoryStream stream = new();
		using BinaryWriter writer = new( stream );
		stream.SetLength( DataStart );
		stream.Position = DataStart;

		int[] buckets = CreateBuckets( files.Count );
		using MemoryStream entries = new();
		using BinaryWriter entryWriter = new( entries );
		for ( int i = 0; i < files.Count; i++ )
		{
			byte[] name = Encoding.UTF8.GetBytes( files[i].Name );
			int at = (int)entries.Position;
			ref int bucket = ref buckets[Hash( Root, name ) % (uint)buckets.Length];
			entryWriter.Write( Root );
			entryWriter.Write( i == files.Count - 1 ? None : at + FileSize + Align( name.Length, NameAlignment ) );
			entryWriter.Write( stream.Position - DataStart );
			entryWriter.Write( (long)files[i].Data.Length );
			entryWriter.Write( bucket );
			entryWriter.Write( name.Length );
			entryWriter.Write( name );
			entryWriter.Write( new byte[Align( name.Length, NameAlignment ) - name.Length] );
			bucket = at;

			writer.Write( files[i].Data );
			writer.Write( new byte[Align( files[i].Data.Length, DataAlignment ) - files[i].Data.Length] );
		}

		int[] directoryBuckets = CreateBuckets( 1 );
		directoryBuckets[Hash( Root, [] ) % (uint)directoryBuckets.Length] = Root;

		long[] header = new long[HeaderSize / sizeof( long )];
		header[0] = HeaderSize;
		header[^1] = DataStart;
		WriteTable( writer, header, 1, ToBytes( directoryBuckets ) );
		WriteTable( writer, header, 3, ToBytes( [Root, None, None, files.Count > 0 ? 0 : None, None, 0] ) );
		WriteTable( writer, header, 5, ToBytes( buckets ) );
		WriteTable( writer, header, 7, entries.ToArray() );

		stream.Position = 0;
		foreach ( long value in header )
			writer.Write( value );
		return stream.ToArray();
	}

	private static void WriteTable( BinaryWriter writer, long[] header, int index, byte[] table )
	{
		header[index] = writer.BaseStream.Position;
		header[index + 1] = table.Length;
		writer.Write( table );
	}

	private static int[] CreateBuckets( int entries )
	{
		int[] buckets = new int[Math.Max( entries | 1, MinimumBuckets )];
		Array.Fill( buckets, None );
		return buckets;
	}

	private static uint Hash( int parent, byte[] name )
	{
		uint hash = HashSeed ^ (uint)parent;
		foreach ( byte letter in name )
			hash = BitOperations.RotateRight( hash, 5 ) ^ letter;
		return hash;
	}

	private static byte[] ToBytes( int[] values )
	{
		byte[] data = new byte[values.Length * sizeof( int )];
		Buffer.BlockCopy( values, 0, data, 0, data.Length );
		return data;
	}

	private static int Align( int value, int alignment ) => (value + alignment - 1) & -alignment;
}
