using System.Buffers.Binary;
using System.IO;
using System.Threading.Tasks;

namespace Emulotl.Switch;

public sealed class Vp9Decoder
{
	private const int TileSizeBytes = 4;

	private readonly List<Vp9Tile> _columns = [];
	private readonly List<Task> _work = [];
	private readonly Vp9FilterWave _filter;

	public Vp9Frame Frame { get; } = new();

	public Vp9Decoder()
	{
		_filter = new Vp9FilterWave( Frame );
	}

	public void Decode( byte[] data, int size )
	{
		int columns = 1 << Frame.Parameters.ColumnBits;
		while ( _columns.Count < columns )
			_columns.Add( new Vp9Tile( Frame ) );
		for ( int i = 0; i < columns; i++ )
			_columns[i].Begin( i );
		FindTiles( data, size, columns );

		_work.Clear();
		for ( int i = 1; i < columns; i++ )
			_work.Add( GameTask.RunInThreadAsync( _columns[i].Run ) );
		_columns[0].Run();
		foreach ( Task task in _work )
			task.Wait();

		for ( int i = 0; i < columns; i++ )
			_columns[i].End();
		if ( Frame.LoopFilter.IsActive )
			_filter.Run();
		Frame.End();
	}

	private void FindTiles( byte[] data, int size, int columns )
	{
		int count = columns << Frame.Parameters.RowBits;
		int position = 0;
		for ( int i = 0; i < count; i++ )
		{
			int length = size - position;
			if ( i < count - 1 )
			{
				if ( length < TileSizeBytes )
					throw new InvalidDataException( "A tile is missing" );
				length = BinaryPrimitives.ReadInt32BigEndian( data.AsSpan( position ) );
				position += TileSizeBytes;
			}

			if ( length <= 0 || length > size - position )
				throw new InvalidDataException( "A tile is too long" );
			_columns[i % columns].Add( new ArraySegment<byte>( data, position, length ) );
			position += length;
		}
	}
}
