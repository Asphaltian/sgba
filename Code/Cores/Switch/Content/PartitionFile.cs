using System.Buffers.Binary;
using System.IO;
using System.Text;

namespace Emulotl.Switch;

public sealed class PartitionFile
{
	private const uint Magic = 0x30534650;
	private const uint HashedMagic = 0x30534648;
	private const int HeaderSize = 16;
	private const int EntrySize = 24;
	private const int HashedEntrySize = 64;
	private const int MaximumHeader = 0x100000;

	private readonly Dictionary<string, FileSection> _files = new( StringComparer.OrdinalIgnoreCase );

	public static bool Matches( IFileContent source )
	{
		Span<byte> magic = stackalloc byte[sizeof( uint )];
		return source.Read( 0, magic ) == magic.Length && BinaryPrimitives.ReadUInt32LittleEndian( magic ) == Magic;
	}

	public IEnumerable<string> Names => _files.Keys;

	public PartitionFile( IFileContent source )
	{
		byte[] header = FileReading.Read( source, 0, HeaderSize );
		int entrySize = BinaryPrimitives.ReadUInt32LittleEndian( header ) switch
		{
			Magic => EntrySize,
			HashedMagic => HashedEntrySize,
			_ => throw new InvalidDataException( "This is not a Nintendo Switch package" ),
		};

		int count = BinaryPrimitives.ReadInt32LittleEndian( header.AsSpan( 4 ) );
		int nameSize = BinaryPrimitives.ReadInt32LittleEndian( header.AsSpan( 8 ) );
		long size = HeaderSize + (long)count * entrySize + nameSize;
		if ( count < 0 || nameSize < 0 || size > MaximumHeader )
			throw new InvalidDataException( "The package is damaged" );

		header = FileReading.Read( source, 0, (int)size );
		for ( int i = 0; i < count; i++ )
		{
			ReadOnlySpan<byte> entry = header.AsSpan( HeaderSize + i * entrySize, entrySize );
			ReadOnlySpan<byte> name = header.AsSpan( HeaderSize + count * entrySize + BinaryPrimitives.ReadInt32LittleEndian( entry[16..] ) );
			long start = size + BinaryPrimitives.ReadInt64LittleEndian( entry );
			_files[Encoding.UTF8.GetString( name[..name.IndexOf( (byte)0 )] )] = new FileSection( source, start, BinaryPrimitives.ReadInt64LittleEndian( entry[8..] ) );
		}
	}

	public IFileContent Find( string name ) => _files.GetValueOrDefault( name );
}
