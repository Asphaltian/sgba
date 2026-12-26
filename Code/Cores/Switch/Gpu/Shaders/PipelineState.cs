using System.IO;

namespace Emulotl.Switch;

public enum CullMode : byte
{
	None,
	Back,
	Front,
}

public enum OutputRange : byte
{
	Full,
	Unsigned,
	Signed,
}

public sealed class PipelineState : IEquatable<PipelineState>
{
	public const int AttributeCount = 32;
	public const int BufferCount = 16;

	private const int VertexWord = 0;
	private const int PixelWord = 1;
	private const int OldTargetWord = 2;
	private const int ColorWord = 3;
	private const int BlendWord = 4;
	private const int DepthWord = 5;
	private const int StencilWord = 6;
	private const int StencilFrontWord = 7;
	private const int StencilBackWord = 8;
	private const int RasterWord = 9;
	private const int BiasWord = 10;
	private const int SlopeWord = 11;
	private const int BiasClampWord = 12;
	private const int AttributeWord = 13;
	private const int StrideWord = AttributeWord + AttributeCount;
	private const int DivisorWord = StrideWord + BufferCount;
	private const int GeometryWord = DivisorWord + BufferCount;
	private const int FeedbackWord = GeometryWord + 1;
	private const int WordCount = FeedbackWord + 1;
	private const int TestedBit = 3;
	private const int OldRasterStart = 5;
	private const int OldRasterLength = 7;
	private const int OldAlphaTestStart = 8;
	private const int OldAlphaTestLength = 4;

	private readonly uint[] _words;

	public TranslatedShader Vertex { get; private set; }
	public TranslatedShader Geometry { get; private set; }
	public TranslatedShader Pixel { get; private set; }
	public FeedbackLayout Feedback { get; private set; }
	public bool IsVertexRun => Vertex.WritesMemory || Feedback is not null;
	public TranslatedShader LastBeforePixel => Geometry ?? Vertex;
	public bool IsLayered => LastBeforePixel.WritesLayer;

	public PipelineState() => _words = new uint[WordCount];

	private PipelineState( PipelineState other )
	{
		_words = [.. other._words];
		Vertex = other.Vertex;
		Geometry = other.Geometry;
		Pixel = other.Pixel;
		Feedback = other.Feedback;
	}

	public PipelineState Copy() => new( this );

	public PipelineState GetShape()
	{
		PipelineState shape = Copy();
		shape._words.AsSpan( ColorWord..RasterWord ).Clear();
		shape._words.AsSpan( BiasWord..AttributeWord ).Clear();
		shape._words[RasterWord] &= ~RenderSettings.RasterBits;
		return shape;
	}

	public static PipelineState Read( BinaryReader reader, TranslatedShader vertex, TranslatedShader geometry, TranslatedShader pixel, FeedbackLayout feedback )
	{
		PipelineState state = new();
		for ( int i = 0; i < GeometryWord; i++ )
			state._words[i] = reader.ReadUInt32();
		state.SetShaders( vertex, geometry, pixel );
		state.SetFeedback( feedback );
		state.Simplify();
		return state;
	}

	private void Simplify()
	{
		IsTested |= GetRaster( OldAlphaTestStart, OldAlphaTestLength ) is > 0 and < 8;
		SetRaster( OldRasterStart, OldRasterLength, 0 );
		_words[OldTargetWord] = 0;
	}

	public void Write( BinaryWriter writer )
	{
		foreach ( uint word in _words.AsSpan( 0, GeometryWord ) )
			writer.Write( word );
	}

	public Span<uint> Attributes => _words.AsSpan( AttributeWord, AttributeCount );
	public Span<uint> Strides => _words.AsSpan( StrideWord, BufferCount );
	public Span<uint> Divisors => _words.AsSpan( DivisorWord, BufferCount );

	public RenderSettings Settings => new RenderSettings
	{
		Raster = _words[RasterWord] & RenderSettings.RasterBits,
		ColorMask = ColorMask,
		Blend = Blend,
		Depth = Depth,
		Stencil = Stencil,
		StencilFront = StencilFront,
		StencilBack = StencilBack,
		DepthBias = DepthBias,
		SlopeBias = SlopeBias,
		BiasLimit = BiasLimit,
	}.Simplify();

	public uint ColorMask { get => _words[ColorWord]; set => _words[ColorWord] = value; }
	public uint Blend { get => _words[BlendWord]; set => _words[BlendWord] = value; }
	public uint Depth { get => _words[DepthWord]; set => _words[DepthWord] = value; }
	public uint Stencil { get => _words[StencilWord]; set => _words[StencilWord] = value; }
	public uint StencilFront { get => _words[StencilFrontWord]; set => _words[StencilFrontWord] = value; }
	public uint StencilBack { get => _words[StencilBackWord]; set => _words[StencilBackWord] = value; }
	public int DepthBias { get => (int)_words[BiasWord]; set => _words[BiasWord] = (uint)value; }
	public float SlopeBias { get => BitConverter.UInt32BitsToSingle( _words[SlopeWord] ); set => _words[SlopeWord] = BitConverter.SingleToUInt32Bits( value ); }
	public float BiasLimit { get => BitConverter.UInt32BitsToSingle( _words[BiasClampWord] ); set => _words[BiasClampWord] = BitConverter.SingleToUInt32Bits( value ); }

	public CullMode Cull { get => (CullMode)(_words[RasterWord] & 3); set => SetRaster( 0, 2, (uint)value ); }
	public bool IsWireframe { get => GetRaster( 2, 1 ) != 0; set => SetRaster( 2, 1, value ? 1u : 0u ); }
	public bool IsTested { get => GetRaster( TestedBit, 1 ) != 0; set => SetRaster( TestedBit, 1, value ? 1u : 0u ); }
	public bool IsDepthClamped { get => GetRaster( 4, 1 ) != 0; set => SetRaster( 4, 1, value ? 1u : 0u ); }
	public bool IsPoint { get => GetRaster( 12, 1 ) != 0; set => SetRaster( 12, 1, value ? 1u : 0u ); }
	public bool HasProgramPointSize { get => GetRaster( 13, 1 ) != 0; set => SetRaster( 13, 1, value ? 1u : 0u ); }
	public bool IsPointFlipped { get => GetRaster( 14, 1 ) != 0; set => SetRaster( 14, 1, value ? 1u : 0u ); }
	public bool HasAlphaCoverage { get => GetRaster( 15, 1 ) != 0; set => SetRaster( 15, 1, value ? 1u : 0u ); }
	public int ClipDistances { get => (int)GetRaster( 16, 8 ); set => SetRaster( 16, 8, (uint)value ); }
	public int InputVertices { get => (int)GetRaster( 24, 2 ); set => SetRaster( 24, 2, (uint)value ); }
	public bool IsCounted { get => GetRaster( 26, 1 ) != 0; set => SetRaster( 26, 1, value ? 1u : 0u ); }

	private uint GetRaster( int start, int length ) => _words[RasterWord] >> start & (1u << length) - 1;

	private void SetRaster( int start, int length, uint value )
	{
		uint mask = (1u << length) - 1 << start;
		_words[RasterWord] = _words[RasterWord] & ~mask | value << start & mask;
	}

	public void SetShaders( TranslatedShader vertex, TranslatedShader geometry, TranslatedShader pixel )
	{
		Vertex = vertex;
		Geometry = geometry;
		Pixel = pixel;
		_words[VertexWord] = (uint)vertex.Id;
		_words[GeometryWord] = (uint)(geometry?.Id ?? 0);
		_words[PixelWord] = (uint)(pixel?.Id ?? 0);
	}

	public void SetFeedback( FeedbackLayout feedback )
	{
		Feedback = feedback;
		_words[FeedbackWord] = (uint)(feedback?.Id ?? 0);
	}

	public bool Equals( PipelineState other ) => other is not null && _words.AsSpan().SequenceEqual( other._words );

	public override bool Equals( object other ) => Equals( other as PipelineState );

	public override int GetHashCode()
	{
		const uint Prime = 0x9E3779B1;

		ReadOnlySpan<uint> words = _words;
		uint a = 1, b = 2, c = 3, d = 4;
		for ( ; words.Length >= 4; words = words[4..] )
		{
			a = (a ^ words[0]) * Prime;
			b = (b ^ words[1]) * Prime;
			c = (c ^ words[2]) * Prime;
			d = (d ^ words[3]) * Prime;
			a ^= a >> 15;
			b ^= b >> 15;
			c ^= c >> 15;
			d ^= d >> 15;
		}

		foreach ( uint word in words )
			a = (a ^ word) * Prime;
		return HashCode.Combine( a, b, c, d );
	}
}
