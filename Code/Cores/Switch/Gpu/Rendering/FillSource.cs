namespace Emulotl.Switch;

public readonly record struct FillState( uint ColorMask, bool HasDepth, uint StencilMask, uint StencilValue )
{
	public const uint AllStencilBits = 0xFF;

	private const uint DepthWrite = 0x73;
	private const uint ReplaceAlways = 0x7222;
	private const uint FullReadMask = 0xFF << 16;

	public RenderSettings Settings => new()
	{
		Raster = RenderSettings.DepthClampBit,
		ColorMask = ColorMask,
		Depth = HasDepth ? DepthWrite : 0,
		Stencil = StencilMask == 0 ? 0 : 1u | StencilValue << 8 | FullReadMask | StencilMask << 24,
		StencilFront = StencilMask == 0 ? 0 : ReplaceAlways,
		StencilBack = StencilMask == 0 ? 0 : ReplaceAlways,
	};
}

public static class FillSource
{
	public const int Red = 0;
	public const int Depth = 4;
	public const int Left = 5;
	public const int Top = 6;
	public const int Right = 7;
	public const int Bottom = 8;
	public const int FillWords = 9;

	public const int Image = 0;
	public const int Sampler = 1;
	public const int SourceLeft = 2;
	public const int SourceTop = 3;
	public const int SourceRight = 4;
	public const int SourceBottom = 5;
	public const int PictureWords = 6;

	public const int TargetLeft = 6;
	public const int TargetTop = 7;
	public const int TargetRight = 8;
	public const int TargetBottom = 9;
	public const int Minimum = 10;
	public const int Maximum = 11;
	public const int CopyWords = 12;
	public const int StencilMask = Minimum;

	public const uint EncodeFlag = 1 << 28;
	public const int StencilBits = 8;

	private const string WholeTarget = "unit.x * 2.0 - 1.0, 1.0 - unit.y * 2.0";

	private static readonly string _targetArea =
		$"lerp( asfloat( uint2( Heap[record + {TargetLeft}], Heap[record + {TargetTop}] ) ), asfloat( uint2( Heap[record + {TargetRight}], Heap[record + {TargetBottom}] ) ), unit )";

	private const string FillVaryings = """
		struct Varyings
		{
			nointerpolation float4 color : TEXCOORD0;
			float4 position : SV_Position;
		};

		""";

	private static readonly string _fillVertex = $$"""
		[shader( "vertex" )]
		Varyings MainVs( uint index : SV_VertexID, uint record : SV_StartInstanceLocation )
		{
			Varyings result;
			result.color = asfloat( uint4( Heap[record], Heap[record + 1], Heap[record + 2], Heap[record + 3] ) );
			float2 low = asfloat( uint2( Heap[record + {{Left}}], Heap[record + {{Top}}] ) );
			float2 high = asfloat( uint2( Heap[record + {{Right}}], Heap[record + {{Bottom}}] ) );
			uint corner = index == 3u ? 1u : index == 4u ? 3u : index == 5u ? 2u : index;
			result.position = float4( (corner & 1u) != 0u ? high.x : low.x, (corner & 2u) != 0u ? high.y : low.y, asfloat( Heap[record + {{Depth}}] ), 1.0 );
			return result;
		}

		""";

	private const string PictureVaryings = """
		struct Varyings
		{
			float2 at : TEXCOORD0;
			nointerpolation uint record : TEXCOORD1;
			float4 position : SV_Position;
		};

		""";

	private static string BuildPictureVertex( string position ) => $$"""
		[shader( "vertex" )]
		Varyings MainVs( uint index : SV_VertexID, uint record : SV_StartInstanceLocation )
		{
			Varyings result;
			float2 low = asfloat( uint2( Heap[record + {{SourceLeft}}], Heap[record + {{SourceTop}}] ) );
			float2 high = asfloat( uint2( Heap[record + {{SourceRight}}], Heap[record + {{SourceBottom}}] ) );
			uint corner = index == 3u ? 1u : index == 4u ? 3u : index == 5u ? 2u : index;
			float2 unit = float2( corner & 1u, corner >> 1 );
			result.at = lerp( low, high, unit );
			result.record = record;
			result.position = float4( {{position}}, 0.5, 1.0 );
			return result;
		}

		""";

	private static string BuildPicturePixel( string result ) => $$"""
		[shader( "pixel" )]
		float4 MainPs( Varyings input ) : SV_Target0
		{
			uint state = Heap[input.record + {{Sampler}}];
			Texture2D image = Bindless::GetTexture2D( Heap[input.record + {{Image}}] );
			float4 color = Swizzle( image.SampleLevel( Bindless::GetSampler( state & 0xFFFu ), input.at, 0.0 ), state );
			return {{result}};
		}

		""";

	private static readonly string _depthPixel = $$"""
		[shader( "pixel" )]
		float4 MainPs( Varyings input, out float depth : SV_Depth ) : SV_Target0
		{
			depth = Bindless::GetTexture2D( Heap[input.record + {{Image}}] ).SampleLevel( Bindless::GetSampler( Heap[input.record + {{Sampler}}] & 0xFFFu ), input.at, 0.0 ).x;
			return 0.0;
		}

		""";

	private static readonly string _stencilPixel = $$"""
		[shader( "pixel" )]
		float4 MainPs( Varyings input ) : SV_Target0
		{
			Texture2D image = Bindless::GetTexture2D( Heap[input.record + {{Image}}] );
			uint value = asuint( image.SampleLevel( Bindless::GetSampler( Heap[input.record + {{Sampler}}] & 0xFFFu ), input.at, 0.0 ).x );
			if ( (value & Heap[input.record + {{StencilMask}}]) == 0u ) discard;
			return 0.0;
		}

		""";

	private const string FillPixel = """
		[shader( "pixel" )]
		float4 MainPs( Varyings input ) : SV_Target0
		{
			return input.color;
		}

		""";

	public static IEnumerable<FillState> CommonFills { get; } =
	[
		.. Enumerable.Range( 1, (int)RenderSettings.AllChannels ).Select( mask => new FillState( (uint)mask, false, 0, 0 ) ),
		new FillState( 0, true, 0, 0 ),
		new FillState( 0, false, 0xFF, 0 ),
		new FillState( 0, true, 0xFF, 0 ),
		new FillState( RenderSettings.AllChannels, true, 0, 0 ),
		new FillState( RenderSettings.AllChannels, true, 0xFF, 0 ),
	];

	public static RenderSettings PictureSettings { get; } = new() { ColorMask = RenderSettings.AllChannels };

	public static RenderSettings GetStencilWrite( int bit ) => new FillState( 0, false, 1u << bit, FillState.AllStencilBits ).Settings;

	public static RenderSettings GetStencilTest( int bit )
	{
		const uint Add = 0x110111;
		const uint KeepIfEqual = 0x2000;

		uint value = 1u << bit;
		return new RenderSettings
		{
			Raster = RenderSettings.DepthClampBit,
			ColorMask = RenderSettings.AllChannels,
			Blend = Add,
			Stencil = 1u | value << 8 | value << 16,
			StencilFront = KeepIfEqual,
			StencilBack = KeepIfEqual,
		};
	}

	public static ShaderProgram BuildFill() => new( FillVaryings + _fillVertex, FillVaryings + FillPixel );

	public static ShaderProgram BuildPicture() => BuildPicture( WholeTarget, "float4( color.xyz, 1.0 )" );

	public static ShaderProgram BuildWords() => BuildPicture( WholeTarget, "float4( asfloat( uint( color.x * 255.0 + 0.5 ) ) )" );

	public static ShaderProgram BuildDepthCopy() => new( PictureVaryings + BuildPictureVertex( _targetArea ), PictureVaryings + _depthPixel );

	public static ShaderProgram BuildStencilCopy() => new( PictureVaryings + BuildPictureVertex( _targetArea ), PictureVaryings + _stencilPixel );

	public static ShaderProgram BuildCopy() => BuildPicture( _targetArea,
		$"clamp( color, asfloat( Heap[input.record + {Minimum}] ), asfloat( Heap[input.record + {Maximum}] ) )" );

	private static ShaderProgram BuildPicture( string position, string result )
		=> new( PictureVaryings + BuildPictureVertex( position ), PictureVaryings + BuildPicturePixel( result ) );
}
