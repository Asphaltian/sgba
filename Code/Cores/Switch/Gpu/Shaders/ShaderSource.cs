using System.Globalization;
using System.Text;

namespace Emulotl.Switch;

public static class ShaderSource
{
	private const string Components = "xyzw";
	private const string DefaultPosition = "float4( 0.0, 0.0, 0.0, 1.0 )";
	private const string DefaultOutput = "uint4( 0u, 0u, 0u, 0x3F800000u )";
	private const string DefaultClip = "{ 0.0, 0.0, 0.0, 0.0, 0.0, 0.0, 0.0, 0.0 }";
	private const uint WriteBit = 2;

	private static readonly string[] _comparisons = { "NEVER", "LESS", "EQUAL", "LESS_EQUAL", "GREATER", "NOT_EQUAL", "GREATER_EQUAL", "ALWAYS" };
	private static readonly string[] _stencilOperations = { "KEEP", "ZERO", "REPLACE", "INCR_SAT", "DECR_SAT", "INVERT", "INCR", "DECR" };
	private static readonly string[] _blendOperations = { "ADD", "SUBTRACT", "REV_SUBTRACT", "MIN", "MAX" };
	private static readonly string[] _blendFactors =
	{
		"ZERO", "ONE", "SRC_COLOR", "INV_SRC_COLOR", "SRC_ALPHA", "INV_SRC_ALPHA", "DEST_ALPHA", "INV_DEST_ALPHA",
		"DEST_COLOR", "INV_DEST_COLOR", "SRC_ALPHA_SAT", "BLEND_FACTOR", "SRC1_COLOR", "INV_SRC1_COLOR", "SRC1_ALPHA", "INV_SRC1_ALPHA",
	};

	public static ShaderProgram Build( PipelineState state, RecordLayout layout )
	{
		StringBuilder vertex = new();
		AppendVaryings( vertex, state );
		AppendVertex( vertex, state, layout );
		StringBuilder pixel = new();
		AppendVaryings( pixel, state );
		AppendState( pixel, state );
		AppendPixel( pixel, state, layout );
		return ShaderProgram.ForDraw( vertex.ToString(), pixel.ToString() );
	}

	public static ShaderProgram Build( TranslatedShader shader, StageLayout layout, Vector3Int size )
	{
		StringBuilder text = new();
		text.Append( $"int2 uRecord;\n[numthreads( {size.x}, {size.y}, {size.z} )]\n[shader( \"compute\" )]\n" );
		text.Append( "void MainCs( uint3 thread : SV_GroupThreadID, uint3 group : SV_GroupID )\n{\n" );
		text.Append( $"uint record = {HeapPlace.Join( "uRecord" )};\n" );
		AppendResources( text, shader, layout );
		text.Append( shader.Declarations ).Append( shader.Body ).Append( "}\n" );
		return ShaderProgram.ForCompute( text.ToString() );
	}

	private static void AppendVaryings( StringBuilder text, PipelineState state )
	{
		text.Append( "struct Varyings\n{\n\tfloat w : TEXCOORD0;\n\tnointerpolation uint record : TEXCOORD1;\n" );
		for ( int i = 0; i < TranslatedShader.UserAttributes; i++ )
		{
			if ( state.Pixel is null || state.Pixel.Inputs[i] == 0 )
				continue;

			string type = state.Pixel.Interpolations[i] switch
			{
				Interpolation.Constant => "nointerpolation uint4",
				Interpolation.ScreenLinear => "noperspective float4",
				_ => "float4",
			};
			text.Append( $"\t{type} v{i} : TEXCOORD{i + 2};\n" );
		}

		if ( HasPointCoordinate( state ) )
			text.Append( $"\tfloat2 pointCoordinate : TEXCOORD{TranslatedShader.UserAttributes + 2};\n" );
		text.Append( "\tfloat4 position : SV_Position;\n" );
		if ( (state.ClipDistances & 0xF) != 0 )
			text.Append( "\tfloat4 clipLow : SV_ClipDistance0;\n" );
		if ( (state.ClipDistances & 0xF0) != 0 )
			text.Append( "\tfloat4 clipHigh : SV_ClipDistance1;\n" );
		text.Append( "};\n" );
	}

	private static void AppendResources( StringBuilder text, TranslatedShader shader, StageLayout layout )
	{
		for ( int i = 0; i < layout.Uniforms.Length; i++ )
		{
			if ( layout.Uniforms[i] >= 0 )
				text.Append( $"uint u{i} = Heap[record + {layout.Uniforms[i]}];\n" );
		}

		for ( int i = 0; i < shader.Storages.Count; i++ )
		{
			int word = layout.Storages + i * StageLayout.StorageSize;
			text.Append( $"uint2 s{i} = uint2( Heap[record + {word}], Heap[record + {word + 1}] );\n" );
		}

		for ( int i = 0; i < shader.Textures.Count; i++ )
		{
			int word = layout.Textures + i * StageLayout.TextureSize;
			text.Append( $"uint2 t{i} = uint2( Heap[record + {word}], Heap[record + {word + 1}] );\n" );
		}
	}

	private static void AppendVertex( StringBuilder text, PipelineState state, RecordLayout layout )
	{
		if ( state.Geometry is not null )
			AppendEmission( text, state );
		text.Append( "[shader( \"vertex\" )]\nVaryings MainVs( uint index : SV_VertexID, uint instance : SV_InstanceID, uint record : SV_StartInstanceLocation )\n{\n" );
		if ( state.Geometry is not null )
			AppendGeometry( text, state, layout );
		else
			AppendVertexProgram( text, state, layout, state.IsPoint ? "(index >> 2)" : "index" );

		text.Append( "Varyings result;\nresult.w = position.w;\nresult.record = record;\n" );
		for ( int i = 0; i < TranslatedShader.UserAttributes; i++ )
		{
			if ( IsPassed( state, i ) )
				text.Append( state.Pixel.Interpolations[i] == Interpolation.Constant ? $"result.v{i} = o{i};\n" : $"result.v{i} = asfloat( o{i} );\n" );
		}

		text.Append( $"float3 scale = float3( {ReadFloat( RecordLayout.ScaleX )}, {ReadFloat( RecordLayout.ScaleY )}, {ReadFloat( RecordLayout.ScaleZ )} );\n" );
		text.Append( $"float3 translate = float3( {ReadFloat( RecordLayout.TranslateX )}, {ReadFloat( RecordLayout.TranslateY )}, {ReadFloat( RecordLayout.TranslateZ )} );\n" );
		text.Append( "float3 place = ExactMultiplyAdd( position.xyz, scale, ExactMultiply( float3( position.w ), translate ) );\nresult.position = float4( place, position.w );\n" );
		if ( state.IsPoint )
			AppendPoint( text, state, layout );
		AppendClip( text, state.ClipDistances & 0xF, "clipLow", 0 );
		AppendClip( text, state.ClipDistances >> 4, "clipHigh", 4 );
		text.Append( "return result;\n}\n" );
	}

	private static void AppendVertexProgram( StringBuilder text, PipelineState state, RecordLayout layout, string index )
	{
		text.Append( $"uint vertex = {index} + Heap[record + {RecordLayout.BaseVertex}];\n" );
		AppendResources( text, state.Vertex, layout.Vertex );
		for ( int i = 0; i < PipelineState.AttributeCount; i++ )
		{
			if ( state.Vertex.Inputs[i] != 0 )
				AppendAttribute( text, state, layout, i );
		}

		AppendProgram( text, state.Vertex, state.Geometry ?? state.Pixel );
	}

	private static void AppendProgram( StringBuilder text, TranslatedShader shader, TranslatedShader next )
	{
		for ( int i = 0; i < TranslatedShader.UserAttributes; i++ )
		{
			if ( next is not null && next.Inputs[i] != 0 || shader.Outputs[i] != 0 )
				text.Append( $"uint4 o{i} = {DefaultOutput};\n" );
		}

		text.Append( $"float4 position = {DefaultPosition};\nfloat clip[8] = {DefaultClip};\n" );
		if ( shader.WritesPointSize )
			text.Append( "float pointSize = 1.0;\n" );
		text.Append( shader.Declarations ).Append( shader.Body );
	}

	private static void AppendEmission( StringBuilder text, PipelineState state )
	{
		text.Append( "#define EMIT() { uint place = emitted - wanted; emitted++;" );
		text.Append( " if ( place == 0u ) isSwapped = ((wanted - strip) & 1u) != 0u; if ( place == 2u ) isWhole = strip <= wanted;" );
		text.Append( " if ( place == (isSwapped && corner < 2u ? 1u - corner : corner) ) { keptPosition = position; keptClip = clip;" );
		for ( int i = 0; i < TranslatedShader.UserAttributes; i++ )
		{
			if ( IsPassed( state, i ) )
				text.Append( $" kept{i} = o{i};" );
		}

		text.Append( " } }\n#define CUT() strip = emitted;\n" );
	}

	private static void AppendGeometry( StringBuilder text, PipelineState state, RecordLayout layout )
	{
		TranslatedShader shader = state.Geometry;
		text.Append( $"uint corner = index % 3u;\nuint wanted = index / 3u % {shader.StripTriangles}u;\nuint primitiveIndex = index / {shader.StripTriangles * 3}u;\n" );
		text.Append( $"uint vertexCount = {state.InputVertices}u;\nfloat4 positions[{state.InputVertices}];\n" );
		for ( int i = 0; i < TranslatedShader.UserAttributes; i++ )
		{
			if ( shader.Inputs[i] != 0 )
				text.Append( $"uint4 e{i}[{state.InputVertices}];\n" );
			if ( IsPassed( state, i ) )
				text.Append( $"uint4 kept{i} = {DefaultOutput};\n" );
		}

		text.Append( "for ( uint entry = 0u; entry < vertexCount; entry++ )\n{\n" );
		AppendVertexProgram( text, state, layout, $"Heap[Heap[record + {layout.Indices}] + primitiveIndex * vertexCount + entry]" );
		text.Append( "positions[entry] = position;\n" );
		for ( int i = 0; i < TranslatedShader.UserAttributes; i++ )
		{
			if ( shader.Inputs[i] != 0 )
				text.Append( $"e{i}[entry] = o{i};\n" );
		}

		text.Append( $"}}\nfloat4 keptPosition = {DefaultPosition};\nfloat keptClip[8] = {DefaultClip};\n" );
		text.Append( "uint emitted = 0u;\nuint strip = 0u;\nbool isSwapped = false;\nbool isWhole = false;\n{\n" );
		AppendResources( text, shader, layout.Geometry );
		AppendProgram( text, shader, state.Pixel );
		text.Append( $"}}\nfloat4 position = isWhole ? keptPosition : {DefaultPosition};\nfloat clip[8] = keptClip;\n" );
		for ( int i = 0; i < TranslatedShader.UserAttributes; i++ )
		{
			if ( IsPassed( state, i ) )
				text.Append( $"uint4 o{i} = kept{i};\n" );
		}
	}

	private static bool HasPointCoordinate( PipelineState state ) => state.IsPoint && state.Pixel is { ReadsPointCoordinate: true };

	private static void AppendPoint( StringBuilder text, PipelineState state, RecordLayout layout )
	{
		const string Limits = "1.0, 2047.0";

		string size = state.HasProgramPointSize ? "pointSize" : ReadFloat( layout.Point );
		text.Append( "float2 corner = float2( index & 1u, index >> 1 & 1u );\n" );
		text.Append( $"float2 pointScale = float2( {ReadFloat( layout.Point + RecordLayout.PointScaleX )}, {ReadFloat( layout.Point + RecordLayout.PointScaleY )} );\n" );
		text.Append( $"result.position.xy += (corner - 0.5) * clamp( {size}, {Limits} ) * pointScale * position.w;\n" );
		if ( HasPointCoordinate( state ) )
			text.Append( state.IsPointFlipped ? "result.pointCoordinate = float2( corner.x, 1.0 - corner.y );\n" : "result.pointCoordinate = corner;\n" );
	}

	private static bool IsPassed( PipelineState state, int attribute ) => state.Pixel is not null && state.Pixel.Inputs[attribute] != 0;

	private static void AppendClip( StringBuilder text, int mask, string name, int first )
	{
		if ( mask == 0 )
			return;

		IEnumerable<string> values = Enumerable.Range( 0, 4 ).Select( i => (mask >> i & 1) != 0 ? $"clip[{first + i}]" : "0.0" );
		text.Append( $"result.{name} = float4( {string.Join( ", ", values )} );\n" );
	}

	private static void AppendAttribute( StringBuilder text, PipelineState state, RecordLayout layout, int attribute )
	{
		if ( !VertexFormat.TryDecode( state.Attributes[attribute], out VertexFormat format ) )
		{
			text.Append( $"uint4 a{attribute} = uint4( 0u, 0u, 0u, 0x3F800000u );\n" );
			return;
		}

		uint stride = state.Strides[format.Buffer];
		uint divisor = state.Divisors[format.Buffer];
		string index = divisor switch
		{
			0 => "vertex",
			1 => $"(Heap[record + {RecordLayout.FirstInstance}] + instance)",
			_ => $"(Heap[record + {RecordLayout.FirstInstance}] + instance / {divisor}u)",
		};
		string start = $"Heap[record + {layout.Buffers[format.Buffer]}]";
		bool isAligned = stride % 4 == 0 && format.Offset % 4 == 0;
		string at = isAligned ? $"{start} + {index} * {stride / 4}u + {format.Offset / 4}u" : $"{start} * 4u + {index} * {stride}u + {format.Offset}u";

		text.Append( $"uint4 a{attribute};\n{{\nuint at = {at};\n" );
		int read = -1;
		for ( int i = 0; i < format.Components; i++ )
		{
			int bit = format.GetStart( i );
			if ( read != bit / 32 )
			{
				read = bit / 32;
				text.Append( isAligned ? $"uint word{read} = Heap[at + {read}];\n" : $"uint word{read} = ReadBytes( at + {read * 4}u );\n" );
			}

			text.Append( $"a{attribute}.{Components[i]} = {Convert( format, i, $"word{read}", bit % 32 )};\n" );
		}

		for ( int i = format.Components; i < 4; i++ )
			text.Append( $"a{attribute}.{Components[i]} = {(i < 3 ? "0u" : format.IsInteger ? "1u" : "0x3F800000u")};\n" );
		text.Append( "}\n" );
	}

	private static string Convert( in VertexFormat format, int component, string word, int shift )
	{
		int width = format.GetWidth( component );
		uint maximum = width == 32 ? uint.MaxValue : (1u << width) - 1;
		string raw = width == 32 ? word : $"(({word} >> {shift}) & {maximum}u)";
		string signed = width == 32 ? $"int({word})" : $"(int({word} << {32 - shift - width}) >> {32 - width})";
		return format.Kind switch
		{
			VertexKind.Float when format.IsSmallFloat => $"SmallFloat( {raw}, {(width == 10 ? 5 : 6)}u )",
			VertexKind.Float when width == 16 => $"asuint( f16tof32( {raw} ) )",
			VertexKind.UnsignedNormal => $"asuint( float( {raw} ) / {maximum}.0 )",
			VertexKind.SignedNormal => $"asuint( max( float( {signed} ) / {maximum >> 1}.0, -1.0 ) )",
			VertexKind.UnsignedScaled => $"asuint( float( {raw} ) )",
			VertexKind.SignedScaled => $"asuint( float( {signed} ) )",
			VertexKind.Signed => $"uint( {signed} )",
			_ => raw,
		};
	}

	private static void AppendState( StringBuilder text, PipelineState state )
	{
		void Set( string name, string value ) => text.Append( $"RenderState( {name}, {value} );\n" );

		Set( "CullMode", state.Cull switch
		{
			CullMode.Back => "BACK",
			CullMode.Front => "FRONT",
			_ => "NONE",
		} );
		Set( "FillMode", state.IsWireframe ? "WIREFRAME" : "SOLID" );
		Set( "DepthClipEnable", state.IsDepthClamped ? "false" : "true" );
		if ( state.DepthBias != 0 || state.SlopeBias != 0 )
		{
			Set( "DepthBias", state.DepthBias.ToString( CultureInfo.InvariantCulture ) );
			Set( "SlopeScaleDepthBias", state.SlopeBias.ToString( "R", CultureInfo.InvariantCulture ) );
			Set( "DepthBiasClamp", state.BiasLimit.ToString( "R", CultureInfo.InvariantCulture ) );
		}

		Set( "DepthEnable", (state.Depth & 1) != 0 ? "true" : "false" );
		Set( "DepthWriteEnable", (state.Depth & WriteBit) != 0 ? "true" : "false" );
		Set( "DepthFunc", _comparisons[state.Depth >> 4 & 7] );
		if ( state.HasAlphaCoverage )
			Set( "AlphaToCoverageEnable", "true" );
		AppendStencil( Set, state );
		AppendBlend( Set, state );
	}

	private static void AppendStencil( Action<string, string> set, PipelineState state )
	{
		if ( (state.Stencil & 1) == 0 )
		{
			set( "StencilEnable", "false" );
			return;
		}

		set( "StencilEnable", "true" );
		set( "StencilRef", (state.Stencil >> 8 & 0xFF).ToString() );
		set( "StencilReadMask", (state.Stencil >> 16 & 0xFF).ToString() );
		set( "StencilWriteMask", (state.Stencil >> 24).ToString() );
		AppendFace( set, "", state.StencilFront );
		AppendFace( set, "Back", state.StencilBack );
	}

	private static void AppendFace( Action<string, string> set, string prefix, uint face )
	{
		set( $"{prefix}StencilFailOp", _stencilOperations[face & 7] );
		set( $"{prefix}StencilDepthFailOp", _stencilOperations[face >> 4 & 7] );
		set( $"{prefix}StencilPassOp", _stencilOperations[face >> 8 & 7] );
		set( $"{prefix}StencilFunc", _comparisons[face >> 12 & 7] );
	}

	private static void AppendBlend( Action<string, string> set, PipelineState state )
	{
		string mask = string.Concat( Enumerable.Range( 0, 4 ).Where( i => (state.ColorMask >> i & 1) != 0 ).Select( i => "RGBA"[i] ) );
		set( "ColorWriteEnable0", mask.Length > 0 ? mask : "false" );
		uint blend = state.Blend;
		if ( (blend & 1) == 0 )
		{
			set( "BlendEnable", "false" );
			return;
		}

		set( "BlendEnable", "true" );
		set( "SrcBlend", _blendFactors[blend >> 4 & 15] );
		set( "DstBlend", _blendFactors[blend >> 8 & 15] );
		set( "BlendOp", _blendOperations[blend >> 12 & 7] );
		set( "SrcBlendAlpha", _blendFactors[blend >> 16 & 15] );
		set( "DstBlendAlpha", _blendFactors[blend >> 20 & 15] );
		set( "BlendOpAlpha", _blendOperations[blend >> 24 & 7] );
	}

	private static void AppendPixel( StringBuilder text, PipelineState state, RecordLayout layout )
	{
		TranslatedShader shader = state.Pixel;
		bool writesDepth = shader is not null && shader.WritesDepth;
		text.Append( "struct Output\n{\n\tfloat4 color : SV_Target0;\n" );
		if ( writesDepth )
			text.Append( "\tfloat depth : SV_Depth;\n" );
		text.Append( "};\n" );

		string[] comparisons = { "<", "==", "<=", ">", "!=", ">=" };
		for ( int i = 0; i < PipelineState.NoTarget; i++ )
		{
			text.Append( $"#define COLOR_{i}( r, g, b, a )" );
			if ( i == 0 && state.AlphaTest == 1 )
				text.Append( " discard;" );
			else if ( i == 0 && state.AlphaTest is > 1 and < 8 )
				text.Append( $" if ( !(asfloat( a ) {comparisons[state.AlphaTest - 2]} {ReadFloat( RecordLayout.AlphaReference )}) ) discard;" );
			if ( i == state.Target )
				text.Append( state.Range switch
				{
					OutputRange.Unsigned => " result.color = saturate( float4( asfloat( r ), asfloat( g ), asfloat( b ), asfloat( a ) ) );",
					OutputRange.Signed => " result.color = clamp( float4( asfloat( r ), asfloat( g ), asfloat( b ), asfloat( a ) ), -1.0, 1.0 );",
					_ => " result.color = float4( asfloat( r ), asfloat( g ), asfloat( b ), asfloat( a ) );",
				} );
			text.Append( '\n' );
		}

		text.Append( "#define DEPTH( value ) result.depth = value;\n" );
		text.Append( "[shader( \"pixel\" )]\nOutput MainPs( Varyings input, bool isHostFront : SV_IsFrontFace )\n{\nOutput result;\nresult.color = 0.0;\n" );
		if ( writesDepth )
			text.Append( "result.depth = 0.0;\n" );
		text.Append( state.IsPoint ? "bool isFront = true;\n" : state.IsFaceFlipped ? "bool isFront = !isHostFront;\n" : "bool isFront = isHostFront;\n" );
		text.Append( "uint record = input.record;\nfloat4 fragment = float4( input.position.xyz, 1.0 / input.w );\n" );
		if ( state.IsScissored )
		{
			text.Append( $"if ( fragment.x < {ReadFloat( RecordLayout.ScissorLeft )} || fragment.y < {ReadFloat( RecordLayout.ScissorTop )}" );
			text.Append( $" || fragment.x > {ReadFloat( RecordLayout.ScissorRight )} || fragment.y > {ReadFloat( RecordLayout.ScissorBottom )} ) discard;\n" );
		}

		if ( shader is not null )
		{
			AppendResources( text, shader, layout.Pixel );
			for ( int i = 0; i < TranslatedShader.UserAttributes; i++ )
			{
				if ( shader.Inputs[i] != 0 )
					text.Append( shader.Interpolations[i] == Interpolation.Constant ? $"uint4 i{i} = input.v{i};\n" : $"float4 i{i} = input.v{i};\n" );
			}

			if ( shader.ReadsPointCoordinate )
				text.Append( state.IsPoint ? "float2 pointCoordinate = input.pointCoordinate;\n" : "float2 pointCoordinate = 0.0;\n" );
			text.Append( shader.Declarations ).Append( shader.Body );
		}

		text.Append( "return result;\n}\n" );
	}

	private static string ReadFloat( int word ) => $"asfloat( Heap[record + {word}] )";
}
