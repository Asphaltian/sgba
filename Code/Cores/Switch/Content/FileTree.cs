using System.Buffers.Binary;
using System.Text;

namespace Emulotl.Switch;

public sealed class FileTree
{
	private const int HeaderSize = 0x50;
	private const int FirstFileOffset = 12;
	private const int FileSize = 0x20;
	private const int NoFile = -1;
	private const int MaximumNames = 0x4000000;

	private readonly Dictionary<string, FileSection> _files = new( StringComparer.Ordinal );

	public IEnumerable<string> Names => _files.Keys;

	public FileTree( IFileContent source )
	{
		byte[] header = FileReading.Read( source, 0, HeaderSize );
		byte[] directories = ReadTable( source, header, 3 );
		byte[] files = ReadTable( source, header, 7 );
		long data = Word( header, 9 );
		int at = BinaryPrimitives.ReadInt32LittleEndian( directories.AsSpan( FirstFileOffset ) );
		while ( at != NoFile )
		{
			ReadOnlySpan<byte> entry = files.AsSpan( at );
			int length = BinaryPrimitives.ReadInt32LittleEndian( entry[28..] );
			long offset = BinaryPrimitives.ReadInt64LittleEndian( entry[8..] );
			long size = BinaryPrimitives.ReadInt64LittleEndian( entry[16..] );
			_files[Encoding.UTF8.GetString( entry.Slice( FileSize, length ) )] = new FileSection( source, data + offset, size );
			at = BinaryPrimitives.ReadInt32LittleEndian( entry[4..] );
		}
	}

	public IFileContent Find( string name ) => _files.GetValueOrDefault( name );

	private static long Word( byte[] header, int index ) => BinaryPrimitives.ReadInt64LittleEndian( header.AsSpan( index * 8 ) );

	private static byte[] ReadTable( IFileContent source, byte[] header, int index )
		=> FileReading.Read( source, Word( header, index ), (int)Math.Min( Word( header, index + 1 ), MaximumNames ) );
}
