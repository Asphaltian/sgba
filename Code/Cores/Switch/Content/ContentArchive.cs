using System.Buffers.Binary;
using System.IO;

namespace Emulotl.Switch;

public enum ContentKind
{
	Program,
	Meta,
	Control,
	Manual,
	Data,
	PublicData,
}

public sealed class ContentArchive
{
	private const uint Magic = 0x3341434E;
	private const uint TableMagic = 0x52544B42;
	private const int SectionCount = 4;
	private const int HeaderSize = 0xC00;
	private const int SectionHeaderSize = 0x200;
	private const int BlockSize = 0x200;
	private const int KeySize = 16;
	private const int CounterKeyIndex = 2;
	private const int PartitionKind = 1;
	private const int PlainEncryption = 1;
	private const int CounterEncryption = 3;
	private const int PatchEncryption = 4;
	private const int MergeInfo = 0x100;
	private const int CounterInfo = 0x120;
	private const int Nonce = 0x140;
	private const int FirstLevel = 0x18;
	private const int LevelSize = 24;
	private const int DataLevel = 5;
	private const int PartitionBlockSize = 0x28;
	private const int PartitionHashes = 0x30;
	private const int PartitionData = 0x40;

	private static readonly string[] AreaNames = ["application", "ocean", "system"];

	private readonly IFileContent _source;
	private readonly byte[] _header;
	private readonly KeySet _keys;
	private AesCipher _cipher;

	public ContentKind Kind => (ContentKind)_header[0x205];
	public ulong ProgramId => BinaryPrimitives.ReadUInt64LittleEndian( _header.AsSpan( 0x210 ) );
	public string RightsId => Convert.ToHexStringLower( _header.AsSpan( 0x230, KeySize ) );
	public bool NeedsTicket => _header.AsSpan( 0x230, KeySize ).ContainsAnyExcept( (byte)0 );

	private int Generation => Math.Max( Math.Max( _header[0x206], _header[0x220] ) - 1, 0 );

	public ContentArchive( IFileContent source, KeySet keys )
	{
		_source = source;
		_keys = keys;
		_header = FileReading.Read( source, 0, HeaderSize );
		ReadOnlySpan<byte> key = keys.Get( "header_key" );
		AesCipher.DecryptSectors( new AesCipher( key[..KeySize] ), new AesCipher( key[KeySize..] ), _header );
		if ( BinaryPrimitives.ReadUInt32LittleEndian( _header.AsSpan( 0x200 ) ) != Magic )
			throw new RomException( "#error.keys_unusable", "The key file does not open the game" );

		if ( !NeedsTicket )
			_cipher = new AesCipher( DecryptKey( $"key_area_key_{AreaNames[_header[0x207]]}_{Generation:x2}", _header.AsSpan( 0x300 + CounterKeyIndex * KeySize, KeySize ) ) );
	}

	public void Unlock( ReadOnlySpan<byte> titleKey ) => _cipher = new AesCipher( DecryptKey( $"titlekek_{Generation:x2}", titleKey ) );

	public PartitionFile OpenPartition( int index )
	{
		if ( !HasSection( index ) || Section( index )[2] != PartitionKind )
			return null;

		IFileContent source = Open( index );
		ReadOnlySpan<byte> section = Section( index );
		int blockSize = BinaryPrimitives.ReadInt32LittleEndian( section[PartitionBlockSize..] );
		return new PartitionFile( new HashedFile( OpenRegion( source, section[PartitionData..] ), OpenRegion( source, section[PartitionHashes..] ), blockSize, false ) );
	}

	public IFileContent OpenFiles( ContentArchive game = null )
	{
		int index = FindFiles();
		if ( index < 0 )
			return game?.OpenFiles();

		IFileContent source = Section( index )[4] == PatchEncryption ? Merge( index, game ) : Open( index );
		ReadOnlySpan<byte> data = Section( index )[(FirstLevel + DataLevel * LevelSize)..];
		ReadOnlySpan<byte> hashes = Section( index )[(FirstLevel + (DataLevel - 1) * LevelSize)..];
		return new HashedFile( OpenRegion( source, data ), OpenRegion( source, hashes ), 1 << BinaryPrimitives.ReadInt32LittleEndian( data[16..] ), true );
	}

	private static FileSection OpenRegion( IFileContent source, ReadOnlySpan<byte> region )
		=> new( source, BinaryPrimitives.ReadInt64LittleEndian( region ), BinaryPrimitives.ReadInt64LittleEndian( region[8..] ) );

	private int FindFiles()
	{
		for ( int i = 0; i < SectionCount; i++ )
		{
			if ( HasSection( i ) && Section( i )[2] != PartitionKind )
				return i;
		}

		return -1;
	}

	private MergedFile Merge( int index, ContentArchive game )
	{
		if ( game is null || game.FindFiles() is not (>= 0 and int files) )
			throw new InvalidDataException( "The update has no game to change" );

		long start = Bound( index, 0 );
		CounterFile plain = new( _source, _cipher, ReadNonce( index ), start, Bound( index, 4 ) - start );
		PatchTable places = OpenTable( plain, Section( index )[MergeInfo..], MergedFile.EntrySize, out _ );
		PatchTable counters = OpenTable( plain, Section( index )[CounterInfo..], PatchCounterFile.EntrySize, out long tableStart );
		PatchCounterFile update = new( _source, _cipher, ReadNonce( index ), start, tableStart, counters );
		return new MergedFile( game.Open( files ), update, places.End, places );
	}

	private static PatchTable OpenTable( IFileContent source, ReadOnlySpan<byte> info, int entrySize, out long start )
	{
		start = BinaryPrimitives.ReadInt64LittleEndian( info );
		if ( BinaryPrimitives.ReadUInt32LittleEndian( info[16..] ) != TableMagic )
			throw new InvalidDataException( "The update has no table of changes" );
		return new PatchTable( new FileSection( source, start, BinaryPrimitives.ReadInt64LittleEndian( info[8..] ) ), BinaryPrimitives.ReadInt32LittleEndian( info[24..] ), entrySize );
	}

	private ulong ReadNonce( int index ) => BinaryPrimitives.ReadUInt64LittleEndian( Section( index )[Nonce..] );

	private byte[] DecryptKey( string name, ReadOnlySpan<byte> key )
	{
		byte[] data = key.ToArray();
		new AesCipher( _keys.Get( name ) ).Decrypt( data );
		return data;
	}

	private bool HasSection( int index ) => Bound( index, 4 ) > Bound( index, 0 );

	private long Bound( int index, int offset ) => (long)BinaryPrimitives.ReadUInt32LittleEndian( _header.AsSpan( 0x240 + index * 16 + offset ) ) * BlockSize;

	private ReadOnlySpan<byte> Section( int index ) => _header.AsSpan( 0x400 + index * SectionHeaderSize, SectionHeaderSize );

	private IFileContent Open( int index )
	{
		long start = Bound( index, 0 );
		long length = Bound( index, 4 ) - start;
		int encryption = Section( index )[4];
		if ( encryption == PlainEncryption )
			return new FileSection( _source, start, length );
		if ( encryption != CounterEncryption )
			throw new InvalidDataException( $"Game data with encryption {encryption} is not supported" );

		return new CounterFile( _source, _cipher, ReadNonce( index ), start, length );
	}
}
