namespace Emulotl.Switch;

public sealed class SplitterTable
{
	private const int HeaderSize = 32;
	private const int HeaderMagic = 'S' | 'N' << 8 | 'D' << 16 | 'H' << 24;
	private const int SplitterMagic = 'S' | 'N' << 8 | 'D' << 16 | 'I' << 24;
	private const int DestinationMagic = 'S' | 'N' << 8 | 'D' << 16 | 'D' << 24;
	private const int SplitterSize = 16;
	private const int SplitterPadding = 12;

	private readonly RendererLayout _layout;
	private readonly SplitterDestination[] _destinations;
	private readonly SplitterDestination[][] _splitters;

	public bool IsUsed => _splitters.Length > 0 && _destinations.Length > 0;

	public SplitterTable( RendererLayout layout )
	{
		_layout = layout;
		_splitters = new SplitterDestination[layout.HasSplitters ? layout.SplitterCount : 0][];
		_destinations = new SplitterDestination[layout.HasSplitters ? layout.DestinationCount : 0];
		Array.Fill( _splitters, [] );
		for ( int i = 0; i < _destinations.Length; i++ )
			_destinations[i] = new SplitterDestination( layout );
	}

	public ReadOnlySpan<SplitterDestination> GetDestinations( int splitter )
		=> (uint)splitter < (uint)_splitters.Length ? _splitters[splitter] : default( ReadOnlySpan<SplitterDestination> );

	public bool Update( ReadOnlySpan<byte> data )
	{
		if ( !IsUsed )
			return true;
		if ( data.Length < HeaderSize || RendererData.ReadInt32( data, 0 ) != HeaderMagic )
			return false;

		int splitterCount = RendererData.ReadInt32( data, 4 );
		int destinationCount = RendererData.ReadInt32( data, 8 );
		data = data[HeaderSize..];
		for ( int i = 0; i < splitterCount && data.Length >= SplitterSize && RendererData.ReadInt32( data, 0 ) == SplitterMagic; i++ )
		{
			if ( !UpdateSplitter( ref data ) )
				return false;
		}

		int size = SplitterDestination.GetDataSize( _layout );
		for ( int i = 0; i < destinationCount && data.Length >= size && RendererData.ReadInt32( data, 0 ) == DestinationMagic; i++ )
		{
			int id = RendererData.ReadInt32( data, 4 );
			if ( (uint)id < (uint)_destinations.Length )
				_destinations[id].Update( data );
			data = data[size..];
		}

		return true;
	}

	private bool UpdateSplitter( ref ReadOnlySpan<byte> data )
	{
		int id = RendererData.ReadInt32( data, 4 );
		int count = RendererData.ReadInt32( data, 12 );
		data = data[SplitterSize..];
		if ( (uint)id < (uint)_splitters.Length )
		{
			if ( count < 0 || count > data.Length / sizeof( int ) )
				return false;

			Connect( id, data[..(count * sizeof( int ))] );
			data = data[(count * sizeof( int ))..];
		}

		if ( data.Length < SplitterPadding )
			return false;

		data = data[SplitterPadding..];
		return true;
	}

	private void Connect( int id, ReadOnlySpan<byte> data )
	{
		int count = Math.Min( data.Length / sizeof( int ), _destinations.Length );
		if ( !_layout.HasFreeSplitterSizes )
			count = Math.Min( count, _destinations.Length / _splitters.Length );
		if ( _splitters[id].Length != count )
			_splitters[id] = new SplitterDestination[count];

		for ( int i = 0; i < count; i++ )
		{
			int destination = RendererData.ReadInt32( data, i * sizeof( int ) );
			_splitters[id][i] = _destinations[Math.Clamp( destination, 0, _destinations.Length - 1 )];
		}
	}

	public void Commit()
	{
		foreach ( SplitterDestination[] splitter in _splitters )
		{
			foreach ( SplitterDestination destination in splitter )
				destination.Commit();
		}
	}
}
