namespace Emulotl.Switch;

public readonly record struct FillState( uint ColorMask, bool HasDepth, uint StencilMask, uint StencilValue );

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

	public const uint EncodeFlag = 1 << 28;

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
		RenderState( CullMode, NONE );
		RenderState( DepthEnable, false );
		RenderState( DepthWriteEnable, false );
		RenderState( BlendEnable, false );
		[shader( "pixel" )]
		float4 MainPs( Varyings input ) : SV_Target0
		{
			uint state = Heap[input.record + {{Sampler}}];
			Texture2D image = Bindless::GetTexture2D( Heap[input.record + {{Image}}] );
			float4 color = Swizzle( image.SampleLevel( Bindless::GetSampler( state & 0xFFFu ), input.at, 0.0 ), state );
			return {{result}};
		}

		""";

	public static ShaderProgram Picture { get; } = BuildPicture( "unit.x * 2.0 - 1.0, 1.0 - unit.y * 2.0", "float4( color.xyz, 1.0 )" );

	public static ShaderProgram Copy { get; } = BuildPicture(
		$"lerp( asfloat( uint2( Heap[record + {TargetLeft}], Heap[record + {TargetTop}] ) ), asfloat( uint2( Heap[record + {TargetRight}], Heap[record + {TargetBottom}] ) ), unit )",
		$"clamp( color, asfloat( Heap[input.record + {Minimum}] ), asfloat( Heap[input.record + {Maximum}] ) )" );

	private static ShaderProgram BuildPicture( string position, string result )
		=> ShaderProgram.ForDraw( PictureVaryings + BuildPictureVertex( position ), PictureVaryings + BuildPicturePixel( result ) );

	public static ShaderProgram BuildFill( FillState state )
	{
		string mask = string.Concat( Enumerable.Range( 0, 4 ).Where( i => (state.ColorMask >> i & 1) != 0 ).Select( i => "RGBA"[i] ) );
		string pixel = $$"""
			RenderState( CullMode, NONE );
			RenderState( DepthClipEnable, false );
			RenderState( DepthEnable, {{(state.HasDepth ? "true" : "false")}} );
			RenderState( DepthWriteEnable, {{(state.HasDepth ? "true" : "false")}} );
			RenderState( DepthFunc, ALWAYS );
			RenderState( StencilEnable, {{(state.StencilMask != 0 ? "true" : "false")}} );
			RenderState( StencilRef, {{state.StencilValue}} );
			RenderState( StencilReadMask, 255 );
			RenderState( StencilWriteMask, {{state.StencilMask}} );
			RenderState( StencilFailOp, REPLACE );
			RenderState( StencilDepthFailOp, REPLACE );
			RenderState( StencilPassOp, REPLACE );
			RenderState( StencilFunc, ALWAYS );
			RenderState( BackStencilFailOp, REPLACE );
			RenderState( BackStencilDepthFailOp, REPLACE );
			RenderState( BackStencilPassOp, REPLACE );
			RenderState( BackStencilFunc, ALWAYS );
			RenderState( BlendEnable, false );
			RenderState( ColorWriteEnable0, {{(mask.Length > 0 ? mask : "false")}} );
			[shader( "pixel" )]
			float4 MainPs( Varyings input ) : SV_Target0
			{
				return input.color;
			}
			""";
		return ShaderProgram.ForDraw( FillVaryings + _fillVertex, FillVaryings + pixel );
	}
}
