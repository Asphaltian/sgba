using System.Globalization;
using System.Text;

namespace Emulotl.Switch;

public static class ShaderSource
{
	public const string SharedWords = "groupWords";
	public const string Image = "Image";

	private const int VerticesPerGroup = 64;
	private const int ClipCount = 8;
	private const string Components = "xyzw";
	private const string DefaultPosition = "float4( 0.0, 0.0, 0.0, 1.0 )";
	private const string HiddenPosition = "float4( 2.0, 2.0, 2.0, 1.0 )";
	private const string DefaultOutput = "uint4( 0u, 0u, 0u, 0x3F800000u )";
	private const string DefaultClip = "{ 0.0, 0.0, 0.0, 0.0, 0.0, 0.0, 0.0, 0.0 }";

	public static ShaderProgram Build( PipelineState state, RecordLayout layout )
	{
		if ( state.IsVertexRun )
			return BuildVertexRun( state, layout );

		StringBuilder vertex = new();
		AppendVaryings( vertex, state );
		AppendVertex( vertex, state, layout );
		StringBuilder pixel = new();
		AppendVaryings( pixel, state );
		AppendPixel( pixel, state, layout );
		return new ShaderProgram( vertex.ToString(), pixel.ToString() );
	}

	public static ShaderProgram Build( TranslatedShader shader, StageLayout layout, Vector3Int size )
	{
		StringBuilder text = new();
		if ( shader.UsesSharedMemory )
			text.Append( $"groupshared uint {SharedWords}[{Math.Max( shader.Memory.Shared / 4, 1 )}];\n" );
		AppendCompute( text, size );
		AppendResources( text, shader, layout );
		text.Append( shader.Declarations ).Append( shader.Body ).Append( "}\n" );
		return new ShaderProgram( text.ToString() ) { Source = shader, Size = size };
	}

	private static ShaderProgram BuildVertexRun( PipelineState state, RecordLayout layout )
	{
		StringBuilder text = new();
		Vector3Int size = new( VerticesPerGroup, 1, 1 );
		AppendCompute( text, size );
		text.Append( $"uint entry = group.x * {VerticesPerGroup}u + thread.x;\nuint instance = group.y;\nif ( entry < Heap[record + {layout.Count}] )\n{{\n" );
		AppendVertexProgram( text, state, layout, $"Heap[Heap[record + {layout.Indices}] + entry]" );
		for ( int i = 0; i < FeedbackLayout.StreamCount && state.Feedback is not null; i++ )
			AppendFeedback( text, state, layout, i );
		text.Append( "}\n}\n" );
		return new ShaderProgram( text.ToString() ) { Size = size };
	}

	private static void AppendFeedback( StringBuilder text, PipelineState state, RecordLayout layout, int stream )
	{
		int stride = state.Feedback.GetStride( stream );
		if ( stride == 0 )
			return;

		int place = layout.Feedback + stream * StageLayout.StorageSize;
		text.Append( $"uint at{stream} = (instance * Heap[record + {layout.Count}] + entry) * {stride}u;\n" );
		text.Append( $"if ( at{stream} + {stride}u <= Heap[record + {place + 1}] )\n{{\nat{stream} = at{stream} + Heap[record + {place}];\n" );
		foreach ( (int word, int attribute) in state.Feedback.GetOutputs( stream ) )
			text.Append( $"Heap[at{stream} + {word}] = {ReadOutput( state.Vertex, attribute )};\n" );
		text.Append( "}\n" );
	}

	private static string ReadOutput( TranslatedShader shader, int offset )
	{
		const int PointSize = 0x6C;
		const int Position = 0x70;
		const int UserAttributes = 0x80;

		int index = offset - UserAttributes >> 4;
		char component = Components[offset >> 2 & 3];
		return offset switch
		{
			PointSize when shader.WritesPointSize => "asuint( pointSize )",
			>= Position and < UserAttributes => $"asuint( position.{component} )",
			>= UserAttributes when index < TranslatedShader.UserAttributes && shader.Outputs[index] != 0 => $"o{index}.{component}",
			_ => component == 'w' ? "0x3F800000u" : "0u",
		};
	}

	private static void AppendCompute( StringBuilder text, Vector3Int size )
	{
		text.Append( "int2 uRecord < Attribute( \"uRecord\" ); >;\n" );
		text.Append( $"[numthreads( {size.x}, {size.y}, {size.z} )]\n[shader( \"compute\" )]\n" );
		text.Append( "void MainCs( uint3 thread : SV_GroupThreadID, uint3 group : SV_GroupID )\n{\n" );
		text.Append( $"uint record = {HeapPlace.Join( "uRecord" )};\n" );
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
		if ( HasLayer( state ) )
			text.Append( $"\tnointerpolation uint layer : TEXCOORD{TranslatedShader.UserAttributes + 3};\n" );
		text.Append( "\tfloat4 position : SV_Position;\n" );
		if ( state.ClipDistances != 0 )
			text.Append( $"\tfloat clips[{ClipCount}] : SV_ClipDistance;\n" );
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
			text.Append( $"uint3 t{i} = uint3( Heap[record + {word}], Heap[record + {word + 1}], Heap[record + {word + 2}] );\n" );
		}
	}

	private static void AppendVertex( StringBuilder text, PipelineState state, RecordLayout layout )
	{
		if ( state.Geometry is not null )
			AppendEmission( text, state );
		text.Append( "[shader( \"vertex\" )]\nVaryings MainVs( uint index : SV_VertexID, uint instance : SV_InstanceID, uint argument : SV_StartInstanceLocation )\n{\n" );
		text.Append( $"uint record = argument & {RecordLayout.PlaceMask}u;\n" );
		if ( state.Geometry is not null )
			AppendGeometry( text, state, layout );
		else
			AppendVertexProgram( text, state, layout, state.IsPoint ? "(index >> 2)" : "index" );

		text.Append( "Varyings result;\nresult.w = position.w;\nresult.record = argument;\n" );
		for ( int i = 0; i < TranslatedShader.UserAttributes; i++ )
		{
			if ( IsPassed( state, i ) )
				text.Append( state.Pixel.Interpolations[i] == Interpolation.Constant ? $"result.v{i} = o{i};\n" : $"result.v{i} = asfloat( o{i} );\n" );
		}

		text.Append( $"float3 scale = float3( {ReadFloat( RecordLayout.ScaleX )}, {ReadFloat( RecordLayout.ScaleY )}, {ReadFloat( RecordLayout.ScaleZ )} );\n" );
		text.Append( $"float3 translate = float3( {ReadFloat( RecordLayout.TranslateX )}, {ReadFloat( RecordLayout.TranslateY )}, {ReadFloat( RecordLayout.TranslateZ )} );\n" );
		text.Append( "float3 place = ExactMultiplyAdd( position.xyz, scale, ExactMultiply( float3( position.w ), translate ) );\nresult.position = float4( place, position.w );\n" );
		if ( state.IsLayered )
			AppendLayer( text, state, $"Heap[record + {layout.Layer}]" );
		if ( state.IsPoint )
			AppendPoint( text, state, layout );
		AppendClips( text, state.ClipDistances );
		text.Append( "return result;\n}\n" );
	}

	private static void AppendLayer( StringBuilder text, PipelineState state, string target )
	{
		string count = $"{target} >> {RecordLayout.LayerBits}";
		string drawn = $"({target} & {(1 << RecordLayout.LayerBits) - 1}u)";
		text.Append( $"if ( (layer < ({count}) ? layer : 0u) != {drawn} ) result.position = {HiddenPosition};\n" );
		if ( HasLayer( state ) )
			text.Append( "result.layer = layer;\n" );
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

		text.Append( $"float4 position = {DefaultPosition};\n" );
		if ( shader.ClipDistances != 0 )
			text.Append( $"float clip[{ClipCount}] = {DefaultClip};\n" );
		if ( shader.WritesPointSize )
			text.Append( "float pointSize = 1.0;\n" );
		if ( shader.WritesLayer )
			text.Append( "uint layer = 0u;\n" );
		text.Append( shader.Declarations ).Append( shader.Body );
	}

	private static void AppendEmission( StringBuilder text, PipelineState state )
	{
		text.Append( "#define EMIT() { uint place = emitted - wanted; emitted++;" );
		text.Append( " if ( place == 0u ) isSwapped = ((wanted - strip) & 1u) != 0u; if ( place == 2u ) isWhole = strip <= wanted;" );
		text.Append( " if ( place == (isSwapped && corner < 2u ? 1u - corner : corner) ) { keptPosition = position;" );
		if ( state.Geometry.ClipDistances != 0 )
			text.Append( " keptClip = clip;" );
		if ( state.Geometry.WritesLayer )
			text.Append( " keptLayer = layer;" );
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

		text.Append( $"}}\nfloat4 keptPosition = {DefaultPosition};\n" );
		if ( shader.ClipDistances != 0 )
			text.Append( $"float keptClip[{ClipCount}] = {DefaultClip};\n" );
		if ( shader.WritesLayer )
			text.Append( "uint keptLayer = 0u;\n" );
		text.Append( "uint emitted = 0u;\nuint strip = 0u;\nbool isSwapped = false;\nbool isWhole = false;\n{\n" );
		AppendResources( text, shader, layout.Geometry );
		AppendProgram( text, shader, state.Pixel );
		text.Append( $"}}\nfloat4 position = isWhole ? keptPosition : {DefaultPosition};\n" );
		if ( shader.ClipDistances != 0 )
			text.Append( $"float clip[{ClipCount}] = keptClip;\n" );
		if ( shader.WritesLayer )
			text.Append( "uint layer = keptLayer;\n" );
		for ( int i = 0; i < TranslatedShader.UserAttributes; i++ )
		{
			if ( IsPassed( state, i ) )
				text.Append( $"uint4 o{i} = kept{i};\n" );
		}
	}

	private static bool HasLayer( PipelineState state ) => state.IsLayered && state.Pixel is { ReadsLayer: true };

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

	private static void AppendClips( StringBuilder text, int mask )
	{
		if ( mask == 0 )
			return;

		IEnumerable<string> values = Enumerable.Range( 0, ClipCount ).Select( i => (mask >> i & 1) != 0 ? $"clip[{i}]" : "0.0" );
		text.Append( $"float clips[{ClipCount}] = {{ {string.Join( ", ", values )} }};\nresult.clips = clips;\n" );
	}

	private static void AppendAttribute( StringBuilder text, PipelineState state, RecordLayout layout, int attribute )
	{
		if ( !VertexFormat.TryDecode( state.Attributes[attribute], out VertexFormat format ) )
		{
			bool isZero = VertexFormat.IsConstant( state.Attributes[attribute] ) && format.Components == 4;
			text.Append( $"uint4 a{attribute} = uint4( 0u, 0u, 0u, {(isZero ? "0u" : format.IsInteger ? "1u" : "0x3F800000u")} );\n" );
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
				text.Append( isAligned ? $"uint word{read} = ReadWord( at + {read} );\n" : $"uint word{read} = ReadBytes( at + {read * 4}u );\n" );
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
			VertexKind.UnsignedNormal => $"asuint( {Normalize( raw, maximum )} )",
			VertexKind.SignedNormal => $"asuint( max( {Normalize( signed, maximum >> 1 )}, -1.0 ) )",
			VertexKind.UnsignedScaled => $"asuint( float( {raw} ) )",
			VertexKind.SignedScaled => $"asuint( float( {signed} ) )",
			VertexKind.Signed => $"uint( {signed} )",
			_ => raw,
		};
	}

	private static string Normalize( string value, uint maximum )
		=> string.Create( CultureInfo.InvariantCulture, $"ExactDivide( float( {value} ), {maximum}.0, {(1m / maximum):0.0###########################} )" );

	private static void AppendPixel( StringBuilder text, PipelineState state, RecordLayout layout )
	{
		TranslatedShader shader = state.Pixel;
		bool writesDepth = shader is not null && shader.WritesDepth;
		if ( shader is { Image: not null } )
			text.Append( $"RWTexture2D<uint> {Image} < Attribute( \"{Image}\" ); >;\n" );
		if ( state.IsCounted )
			text.Append( $"RWStructuredBuffer<uint> {SampleCounter.Buffer} < Attribute( \"{SampleCounter.Buffer}\" ); >;\n" );
		text.Append( "struct Output\n{\n\tfloat4 color : SV_Target0;\n" );
		if ( writesDepth )
			text.Append( "\tfloat depth : SV_Depth;\n" );
		text.Append( "};\n" );

		text.Append( "#define COLOR( index, r, g, b, a )" );
		if ( state.IsTested )
			text.Append( $" if ( index == 0u && FailsAlphaTest( options >> {RecordLayout.AlphaTestShift} & 7u, asfloat( a ), {ReadFloat( RecordLayout.AlphaReference )} ) ) discard;" );
		text.Append( " if ( index == output ) result.color = LimitColor( float4( asfloat( r ), asfloat( g ), asfloat( b ), asfloat( a ) )," );
		text.Append( $" options >> index * {RecordLayout.RangeBits}u & 3u );\n" );
		text.Append( "#define DEPTH( value ) result.depth = value;\n" );
		if ( state.IsCounted )
			text.Append( "[earlydepthstencil]\n" );
		text.Append( "[shader( \"pixel\" )]\nOutput MainPs( Varyings input, bool isHostFront : SV_IsFrontFace )\n{\nOutput result;\nresult.color = 0.0;\n" );
		if ( writesDepth )
			text.Append( "result.depth = 0.0;\n" );
		text.Append( $"uint record = input.record & {RecordLayout.PlaceMask}u;\nuint output = input.record >> {RecordLayout.OutputShift};\n" );
		text.Append( $"uint options = Heap[record + {RecordLayout.Options}];\n" );
		text.Append( state.IsPoint ? "bool isFront = true;\n" : $"bool isFront = isHostFront != ((options >> {RecordLayout.FlipShift} & 1u) != 0u);\n" );
		text.Append( "float4 fragment = float4( input.position.xyz, rcp( input.w ) );\n" );
		if ( state.IsTested )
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

			if ( shader.ReadsLayer )
				text.Append( state.IsLayered ? "uint layer = input.layer;\n" : "uint layer = 0u;\n" );
			if ( shader.ReadsPointCoordinate )
				text.Append( state.IsPoint ? "float2 pointCoordinate = input.pointCoordinate;\n" : "float2 pointCoordinate = 0.0;\n" );
			text.Append( shader.Declarations ).Append( shader.Body );
		}

		if ( state.IsCounted )
			AppendCounter( text, layout );
		text.Append( "return result;\n}\n" );
	}

	private static void AppendCounter( StringBuilder text, RecordLayout layout )
	{
		text.Append( $"uint counter = Heap[record + {layout.Counter}];\nbool isCounted = IsHelperLane();\n" );
		text.Append( "while ( !isCounted )\n{\nif ( WaveReadLaneFirst( counter ) != counter ) continue;\nuint passed = WaveActiveCountBits( true );\n" );
		text.Append( $"if ( WaveIsFirstLane() ) InterlockedAdd( {SampleCounter.Buffer}[counter], passed );\nisCounted = true;\n}}\n" );
	}

	private static string ReadFloat( int word ) => $"asfloat( Heap[record + {word}] )";
}
