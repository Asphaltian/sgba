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
	public const int Options = 13;
	public const int VertexCode = 14;
	public const int PixelCode = 15;
	public const int DepthBias = 16;
	public const int HeaderSize = 17;
	public const int PointScaleX = 1;
	public const int PointScaleY = 2;
	public const int OutputShift = 29;
	public const int OutputCount = 8;
	public const int RangeBits = 2;
	public const int LayerBits = 16;
	public const int AlphaTestShift = 16;
	public const int FlipShift = 19;
	public const int CullShift = 20;
	public const uint PlaceMask = (1u << OutputShift) - 1;

	private const int PointWords = 3;
	private const int RunWords = 2;

	public int[] Buffers { get; } = new int[PipelineState.BufferCount];
	public int Point { get; }
	public int Layer { get; }
	public int Counter { get; }
	public int Indices { get; }
	public int Count => Indices + 1;
	public int Feedback => Indices + RunWords;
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
		Layer = size;
		if ( state.IsLayered )
			size++;
		Counter = size;
		if ( state.IsCounted )
			size++;
		StageLayout last = Vertex = new StageLayout( state.Vertex, size );
		if ( state.Geometry is not null )
		{
			Indices = last.End;
			last = Geometry = new StageLayout( state.Geometry, Indices + 1 );
		}

		if ( state.Pixel is not null )
			last = Pixel = new StageLayout( state.Pixel, last.End );
		Size = last.End;
		if ( state.IsVertexRun )
		{
			Indices = Size;
			Size = state.Feedback is null ? Feedback : Feedback + FeedbackLayout.StreamCount * StageLayout.StorageSize;
		}
	}
}
