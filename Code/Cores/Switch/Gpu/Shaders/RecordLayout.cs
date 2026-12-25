namespace Emulotl.Switch;

public sealed class RecordLayout
{
	public const int ScaleX = 0;
	public const int ScaleY = 1;
	public const int TranslateX = 2;
	public const int TranslateY = 3;
	public const int ScaleZ = 4;
	public const int TranslateZ = 5;
	public const int BaseVertex = 6;
	public const int FirstInstance = 7;
	public const int ScissorLeft = 8;
	public const int ScissorTop = 9;
	public const int ScissorRight = 10;
	public const int ScissorBottom = 11;
	public const int AlphaReference = 12;
	public const int HeaderSize = 13;
	public const int PointScaleX = 1;
	public const int PointScaleY = 2;

	private const int PointWords = 3;

	public int[] Buffers { get; } = new int[PipelineState.BufferCount];
	public int Point { get; }
	public int Indices { get; }
	public StageLayout Vertex { get; }
	public StageLayout Geometry { get; }
	public StageLayout Pixel { get; }
	public int Size { get; }

	public RecordLayout( PipelineState state )
	{
		int size = HeaderSize;
		Array.Fill( Buffers, -1 );
		for ( int i = 0; i < PipelineState.AttributeCount; i++ )
		{
			if ( state.Vertex.Inputs[i] == 0 || !VertexFormat.TryDecode( state.Attributes[i], out VertexFormat format ) )
				continue;
			if ( Buffers[format.Buffer] < 0 )
				Buffers[format.Buffer] = size++;
		}

		Point = size;
		if ( state.IsPoint )
			size += PointWords;
		StageLayout last = Vertex = new StageLayout( state.Vertex, size );
		if ( state.Geometry is not null )
		{
			Indices = last.End;
			last = Geometry = new StageLayout( state.Geometry, Indices + 1 );
		}

		if ( state.Pixel is not null )
			last = Pixel = new StageLayout( state.Pixel, last.End );
		Size = last.End;
	}
}
