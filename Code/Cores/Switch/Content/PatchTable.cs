using System.Buffers.Binary;
using System.IO;

namespace Emulotl.Switch;

public sealed class PatchTable
{
	private const int NodeSize = 0x4000;
	private const int NodeHeaderSize = 16;
	private const int OffsetsPerNode = (NodeSize - NodeHeaderSize) / sizeof( long );
	private const int MaximumEntries = 1 << 24;

	private readonly byte[] _entries;
	private readonly int _entrySize;
	private readonly long[] _starts;

	public long End { get; }

	public PatchTable( IFileContent source, int count, int entrySize )
	{
		if ( count is <= 0 or > MaximumEntries )
			throw new InvalidDataException( $"A table of {count} patches is not possible" );

		int entriesPerNode = (NodeSize - NodeHeaderSize) / entrySize;
		int sets = (count + entriesPerNode - 1) / entriesPerNode;
		_entrySize = entrySize;
		_entries = new byte[count * entrySize];
		_starts = new long[count];
		long at = (1L + CountInnerNodes( sets )) * NodeSize;
		for ( int read = 0; read < count; at += NodeSize )
		{
			byte[] node = FileReading.Read( source, at, NodeHeaderSize + Math.Min( entriesPerNode, count - read ) * entrySize );
			End = BinaryPrimitives.ReadInt64LittleEndian( node.AsSpan( 8 ) );
			node.AsSpan( NodeHeaderSize ).CopyTo( _entries.AsSpan( read * entrySize ) );
			read += (node.Length - NodeHeaderSize) / entrySize;
		}

		for ( int i = 0; i < count; i++ )
			_starts[i] = BinaryPrimitives.ReadInt64LittleEndian( GetEntry( i ) );
	}

	public ReadOnlySpan<byte> GetEntry( int index ) => _entries.AsSpan( index * _entrySize, _entrySize );

	public long GetStart( int index ) => _starts[index];

	public long GetEnd( int index ) => index + 1 < _starts.Length ? _starts[index + 1] : End;

	public int Find( long offset )
	{
		int index = Array.BinarySearch( _starts, offset );
		index = index < 0 ? ~index - 1 : index;
		if ( index < 0 || offset >= GetEnd( index ) )
			throw new InvalidDataException( $"The update holds nothing at 0x{offset:X}" );
		return index;
	}

	private static int CountInnerNodes( int sets )
	{
		if ( sets <= OffsetsPerNode )
			return 0;

		int inner = (sets + OffsetsPerNode - 1) / OffsetsPerNode;
		return (sets - (OffsetsPerNode - (inner - 1)) + OffsetsPerNode - 1) / OffsetsPerNode;
	}
}
