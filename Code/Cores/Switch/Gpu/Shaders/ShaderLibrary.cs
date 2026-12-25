using System.Text;

namespace Emulotl.Switch;

public static class ShaderLibrary
{
	private static readonly string Helpers = $$"""
		float4 LimitColor( float4 color, uint range )
		{
			return range == {{(int)OutputRange.Unsigned}}u ? saturate( color ) : range == {{(int)OutputRange.Signed}}u ? clamp( color, -1.0, 1.0 ) : color;
		}

		bool FailsAlphaTest( uint test, float alpha, float reference )
		{
			switch ( test )
			{
				case 1u: return true;
				case 2u: return !(alpha < reference);
				case 3u: return !(alpha == reference);
				case 4u: return !(alpha <= reference);
				case 5u: return !(alpha > reference);
				case 6u: return !(alpha != reference);
				case 7u: return !(alpha >= reference);
				default: return false;
			}
		}

		__generic<T>
		[ForceInline]
		T ExactAdd( T first, T second )
		{
			return spirv_asm
			{
				%sum:$$T = OpFAdd $first $second;
				OpDecorate %sum NoContraction;
				result:$$T = OpCopyObject %sum;
			};
		}

		__generic<T>
		[ForceInline]
		T ExactMultiply( T first, T second )
		{
			return spirv_asm
			{
				%product:$$T = OpFMul $first $second;
				OpDecorate %product NoContraction;
				result:$$T = OpCopyObject %product;
			};
		}

		__generic<T>
		[ForceInline]
		T ExactMultiplyAdd( T first, T second, T third )
		{
			return spirv_asm
			{
				%sum:$$T = OpExtInst glsl450 Fma $first $second $third;
				OpDecorate %sum NoContraction;
				result:$$T = OpCopyObject %sum;
			};
		}

		float ExactDivide( float value, float divisor, float inverse )
		{
			float quotient = ExactMultiply( value, inverse );
			return ExactMultiplyAdd( ExactMultiplyAdd( -quotient, divisor, value ), inverse, quotient );
		}

		uint Extract( uint value, uint position, uint size )
		{
			if ( size == 0u || position > 31u ) return 0u;
			value >>= position;
			return size > 31u ? value : value & ((1u << size) - 1u);
		}

		uint ExtractSigned( uint value, uint position, uint size )
		{
			if ( size == 0u ) return 0u;
			int shifted = int(value) >> min( position, 31u );
			if ( size + position > 31u ) return uint(shifted);
			uint unused = 32u - size;
			return uint(int(uint(shifted) << unused) >> unused);
		}

		uint Insert( uint target, uint value, uint position, uint size )
		{
			if ( size == 0u || position > 31u ) return target;
			uint mask = (size > 31u ? 0xFFFFFFFFu : (1u << size) - 1u) << position;
			return (target & ~mask) | ((value << position) & mask);
		}

		uint MultiplyHigh( uint first, uint second, bool isFirstSigned, bool isSecondSigned )
		{
			uint a = first & 0xFFFFu;
			uint b = first >> 16;
			uint c = second & 0xFFFFu;
			uint d = second >> 16;
			uint low = a * c;
			uint middle = b * c + (low >> 16);
			uint other = a * d + (middle & 0xFFFFu);
			uint high = b * d + (middle >> 16) + (other >> 16);
			if ( isFirstSigned && int(first) < 0 ) high -= second;
			if ( isSecondSigned && int(second) < 0 ) high -= first;
			return high;
		}

		uint FunnelLeft( uint low, uint high, uint amount, bool isLong, bool isSigned, bool isWrapped )
		{
			uint limit = isLong ? 64u : 32u;
			if ( isWrapped ) amount &= limit - 1u;
			else if ( amount >= limit ) return 0u;
			if ( amount == 0u ) return high;
			if ( amount >= 32u ) return low << (amount - 32u);
			return (high << amount) | (low >> (32u - amount));
		}

		uint FunnelRight( uint low, uint high, uint amount, bool isLong, bool isSigned, bool isWrapped )
		{
			uint limit = isLong ? 64u : 32u;
			if ( isWrapped ) amount &= limit - 1u;
			else if ( amount >= limit ) return 0u;
			if ( amount == 0u ) return low;
			if ( amount >= 32u ) return isSigned ? uint(int(high) >> (amount - 32u)) : high >> (amount - 32u);
			return (low >> amount) | (high << (32u - amount));
		}

		float RoundEven( float value )
		{
			float lower = floor( value );
			float rest = value - lower;
			if ( rest != 0.5 ) return floor( value + 0.5 );
			return lower * 0.5 == floor( lower * 0.5 ) ? lower : lower + 1.0;
		}

		int ToSigned( float value )
		{
			if ( isnan( value ) ) return 0;
			if ( value >= 2147483648.0 ) return 2147483647;
			if ( value <= -2147483648.0 ) return int(0x80000000u);
			return int(value);
		}

		uint ToUnsigned( float value )
		{
			if ( !(value > 0.0) ) return 0u;
			return value >= 4294967296.0 ? 0xFFFFFFFFu : uint(value);
		}

		float2 UnpackHalves( uint value ) { return float2( f16tof32( value ), f16tof32( value >> 16 ) ); }

		uint PackHalves( float2 value ) { return f32tof16( value.x ) | (f32tof16( value.y ) << 16); }

		float Component( float4 color, uint selector )
		{
			switch ( selector )
			{
				case 2u: return color.x;
				case 3u: return color.y;
				case 4u: return color.z;
				case 5u: return color.w;
				case 6u: return asfloat( 1u );
				case 7u: return 1.0;
				default: return 0.0;
			}
		}

		float3 Encode( float3 color )
		{
			return select( color <= 0.0031308, color * 12.92, 1.055 * pow( max( color, 0.0 ), 1.0 / 2.4 ) - 0.055 );
		}

		float4 Swizzle( float4 color, uint state )
		{
			if ( (state & 0x10000000u) != 0u ) color.xyz = Encode( color.xyz );
			uint order = (state >> 12) & 0xFFFu;
			if ( order == 0xB1Au ) return color;
			return float4( Component( color, order & 7u ), Component( color, (order >> 3) & 7u ), Component( color, (order >> 6) & 7u ), Component( color, order >> 9 ) );
		}

		float4 Pass( float reference, float4 depth, uint state )
		{
			if ( state >> 31 != 0u ) reference = saturate( reference );
			switch ( (state >> 24) & 7u )
			{
				case 0u: return 0.0;
				case 1u: return float4( reference < depth );
				case 2u: return float4( reference == depth );
				case 3u: return float4( reference <= depth );
				case 4u: return float4( reference > depth );
				case 5u: return float4( reference != depth );
				case 6u: return float4( reference >= depth );
				default: return 1.0;
			}
		}

		float3 Fold( float3 position, uint border )
		{
			if ( border == 0u ) return position;
			uint axes = Heap[border];
			return select( bool3( (axes & 8u) != 0u, (axes & 16u) != 0u, (axes & 32u) != 0u ), abs( position ), position );
		}

		float Cover( float texel, float size, bool isLinear )
		{
			if ( isLinear ) return saturate( texel + 0.5 ) * saturate( size - texel + 0.5 );
			return texel >= 0.0 && texel < size ? 1.0 : 0.0;
		}

		float4 Enclose( float4 color, float3 position, uint4 size, float level, uint border, uint state )
		{
			uint axes = Heap[border];
			bool isLinear = (state & 0x8000000u) != 0u;
			float3 extent = float3( max( size.xyz >> uint( max( level + 0.5, 0.0 ) ), 1u ) );
			float3 texel = position * extent;
			float covered = 1.0;
			if ( (axes & 1u) != 0u ) covered *= Cover( texel.x, extent.x, isLinear );
			if ( (axes & 2u) != 0u ) covered *= Cover( texel.y, extent.y, isLinear );
			if ( (axes & 4u) != 0u ) covered *= Cover( texel.z, extent.z, isLinear );
			float4 outside = asfloat( uint4( Heap[border + 1u], Heap[border + 2u], Heap[border + 3u], Heap[border + 4u] ) );
			return color + outside * (1.0 - covered);
		}

		float4 EncloseGather( float4 texels, float2 position, uint4 size, uint channel, uint border )
		{
			uint axes = Heap[border];
			float outside = asfloat( Heap[border + channel - 1u] );
			float2 extent = float2( size.xy );
			float2 low = floor( position * extent - 0.5 );
			bool2 isLowOut = bool2( (axes & 1u) != 0u && (low.x < 0.0 || low.x >= extent.x), (axes & 2u) != 0u && (low.y < 0.0 || low.y >= extent.y) );
			bool2 isHighOut = bool2( (axes & 1u) != 0u && (low.x < -1.0 || low.x >= extent.x - 1.0), (axes & 2u) != 0u && (low.y < -1.0 || low.y >= extent.y - 1.0) );
			if ( isLowOut.x || isHighOut.y ) texels.x = outside;
			if ( isHighOut.x || isHighOut.y ) texels.y = outside;
			if ( isHighOut.x || isLowOut.y ) texels.z = outside;
			if ( isLowOut.x || isLowOut.y ) texels.w = outside;
			return texels;
		}

		float Blend( float4 passed, float2 position, uint4 size, uint state )
		{
			float2 texel = frac( position * float2( size.xy ) - 0.5 );
			float2 weight = (state & 0x8000000u) != 0u ? texel : step( 0.5, texel );
			return lerp( lerp( passed.w, passed.z, weight.x ), lerp( passed.x, passed.y, weight.x ), weight.y );
		}

		uint SelectChannel( uint component, uint state ) { return (state >> (12u + component * 3u)) & 7u; }

		uint2 GetSampleBits( uint state )
		{
			uint count = (state >> 29) & 3u;
			return uint2( (count + 1u) >> 1, count >> 1 );
		}

		int2 SelectSample( int2 position, uint index, uint state )
		{
			uint2 bits = GetSampleBits( state );
			return (position << int2( bits )) + int2( int(index & ((1u << bits.x) - 1u)), int(index >> bits.x) );
		}

		uint4 CountPixels( uint4 size, uint state )
		{
			return uint4( size.xy >> GetSampleBits( state ), size.zw );
		}

		uint ReadWord( uint at ) { return Heap[min( at, {{Renderer.ZeroWord}}u )]; }

		uint ReadBytes( uint address )
		{
			uint shift = (address & 3u) * 8u;
			uint word = ReadWord( address >> 2 );
			return shift == 0u ? word : (word >> shift) | (ReadWord( (address >> 2) + 1u ) << (32u - shift));
		}

		uint ReadUniform( uint start, uint at )
		{
			return at < {{TranslatedShader.UniformLimit}}u ? Heap[start + at] : 0u;
		}

		uint ReadStorage( uint2 storage, uint at )
		{
			return at < storage.y ? Heap[storage.x + at] : 0u;
		}

		uint2 AddOffset( uint2 address, int offset )
		{
			uint low = address.x + uint( offset );
			return uint2( low, address.y + uint( offset >> 31 ) + uint( low < uint( offset ) ) );
		}

		bool IsWithin( uint2 address, uint2 start, uint words )
		{
			return (address.x - start.x) >> 2 < words && address.y - uint( address.x < start.x ) == start.y;
		}

		uint SmallFloat( uint value, uint mantissaBits )
		{
			uint exponent = value >> mantissaBits;
			uint mantissa = value & ((1u << mantissaBits) - 1u);
			if ( exponent == 0u ) return asuint( float( mantissa ) / float( 1u << mantissaBits ) / 16384.0 );
			return ((exponent == 31u ? 255u : exponent + 112u) << 23) | (mantissa << (23u - mantissaBits));
		}
		""";

	private const string Header = "#include \"sbox/pass.slangh\"\nMode( Default );\n";
	private const string Filter = "Bindless::GetSamplerNonUniform( int(image.y & 0xFFFu) )";
	private const string Bindless = "ExternalDescriptorSet g_globalLateBoundBindlessSet Slot 1;\n#include \"sbox/classes/bindless.slangh\"\n";

	public const string DrawHeader = Header + "Mode( Forward );\nStructuredBuffer<uint> Heap < Attribute( \"Heap\" ); >;\n";
	public const string ComputeHeader = Header + "RWStructuredBuffer<uint> Heap < Attribute( \"Heap\" ); >;\n";

	private static readonly TextureKind[] _textures =
	[
		new( "Plane", "Texture2D", "float2", "position", "width, height", "0u" ),
		new( "Planes", "Texture2DArray", "float2", "position.xy", "width, height, layers", "layers" ),
		new( "Volume", "Texture3D", "float3", "position", "width, height, depth", "depth" ),
		new( "Cube", "TextureCube", "float3", "position", "width, height", "0u" ),
		new( "Cubes", "TextureCubeArray", "float3", "position.xyz", "width, height, layers", "layers" ),
	];

	private static readonly LibraryFunction[] _helpers = string.Join( "\n\n", _textures.SelectMany( Describe ).Prepend( Helpers ) )
		.ReplaceLineEndings( "\n" )
		.Split( "\n\n", StringSplitOptions.RemoveEmptyEntries )
		.Select( text => new LibraryFunction( text ) )
		.ToArray();

	private readonly record struct TextureKind( string Shape, string Type, string PlaceType, string Place, string Sizes, string Third )
	{
		public string Image => $"Bindless::Get{Type}( int(image.x) )";
		public string PositionType => IsLayered ? PlaceType.Replace( '3', '4' ).Replace( '2', '3' ) : PlaceType;
		public string FetchType => PositionType.Replace( "float", "int" );
		public bool IsCube => Type.StartsWith( "TextureCube" );
		private bool IsLayered => Type.EndsWith( "Array" );

		public string Fold => IsCube ? "" : PositionType == "float2" ? "position = Fold( float3( position, 0.0 ), image.z ).xy;\n\t" : "position = Fold( position, image.z );\n\t";

		public string Enclose( string color, string level ) => IsCube ? color : $"Finish{Shape}( image, {color}, position, {level} )";
	}

	private sealed class LibraryFunction
	{
		public string Text { get; }
		public string Call { get; }
		public bool UsesTextures { get; }

		public LibraryFunction( string text )
		{
			int end = text.IndexOf( '(' );
			int start = text.LastIndexOf( ' ', end ) + 1;
			Text = text;
			Call = text[start..(end + 1)];
			UsesTextures = text.Contains( "Bindless::" );
		}
	}

	private static IEnumerable<string> Describe( TextureKind kind )
	{
		yield return DescribeSamples( kind );
		if ( !kind.IsCube )
			yield return DescribeBounds( kind );
		if ( kind.Type != "Texture3D" )
			yield return DescribeGathers( kind );
	}

	private static string DescribeSamples( TextureKind kind )
	{
		string level = $"{kind.Image}.CalculateLevelOfDetail( {Filter}, {kind.Place} )";
		return $$"""
			uint4 QuerySize{{kind.Shape}}( uint3 image, uint level )
			{
				uint {{kind.Sizes}}, levels;
				{{kind.Image}}.GetDimensions( level, {{kind.Sizes}}, levels );
				return uint4( width, height, {{kind.Third}}, levels );
			}

			uint4 MeasureSize{{kind.Shape}}( uint3 image, uint level )
			{
				return CountPixels( QuerySize{{kind.Shape}}( image, level ), image.y );
			}

			uint2 MeasureLevel{{kind.Shape}}( uint3 image, {{kind.PlaceType}} position )
			{
				float clamped = {{kind.Image}}.CalculateLevelOfDetail( {{Filter}}, position );
				float unclamped = {{kind.Image}}.CalculateLevelOfDetailUnclamped( {{Filter}}, position );
				return uint2( int2( clamped * 256.0, unclamped * 256.0 ) );
			}

			float4 Sample{{kind.Shape}}( uint3 image, {{kind.PositionType}} position )
			{
				{{kind.Fold}}return {{kind.Enclose( $"{kind.Image}.Sample( {Filter}, position )", $"image.z == 0u ? 0.0 : {level}" )}};
			}

			float4 SampleBias{{kind.Shape}}( uint3 image, {{kind.PositionType}} position, float bias )
			{
				{{kind.Fold}}return {{kind.Enclose( $"{kind.Image}.SampleBias( {Filter}, position, bias )", $"image.z == 0u ? 0.0 : {level} + bias" )}};
			}

			float4 SampleLevel{{kind.Shape}}( uint3 image, {{kind.PositionType}} position, float level )
			{
				{{kind.Fold}}return {{kind.Enclose( $"{kind.Image}.SampleLevel( {Filter}, position, level )", "level" )}};
			}

			float4 SampleGradient{{kind.Shape}}( uint3 image, {{kind.PositionType}} position, {{kind.PlaceType}} x, {{kind.PlaceType}} y )
			{
				{{kind.Fold}}return {{kind.Enclose( $"{kind.Image}.SampleGrad( {Filter}, position, x, y )", "0.0" )}};
			}
			""";
	}

	private static string DescribeBounds( TextureKind kind )
	{
		string offset = kind.PlaceType.Replace( "float", "int" );
		bool isPlane = kind.PositionType == "float2";
		return $$"""
			float4 Finish{{kind.Shape}}( uint3 image, float4 color, {{kind.PositionType}} position, float level )
			{
				if ( image.z == 0u ) return color;
				return Enclose( color, {{(isPlane ? "float3( position, 0.0 )" : "position")}}, QuerySize{{kind.Shape}}( image, 0u ), level, image.z, image.y );
			}

			{{kind.PlaceType}} Shift{{kind.Shape}}( uint3 image, {{kind.PlaceType}} position, {{offset}} offset, float level )
			{
				return position + {{kind.PlaceType}}( offset ) / {{kind.PlaceType}}( QuerySize{{kind.Shape}}( image, uint(level) ).{{(kind.PlaceType == "float2" ? "xy" : "xyz")}} );
			}

			float4 Fetch{{kind.Shape}}( uint3 image, {{kind.FetchType}} position, int level )
			{
				return {{kind.Image}}.Load( {{(isPlane ? "int3" : "int4")}}( position, level ) );
			}
			""";
	}

	private static string DescribeGathers( TextureKind kind ) => $$"""
		float4 GatherChannel{{kind.Shape}}( uint3 image, {{kind.PositionType}} position, uint channel )
		{
			{{kind.Fold}}float4 texels = channel == 2u ? {{kind.Image}}.GatherRed( {{Filter}}, position )
				: channel == 3u ? {{kind.Image}}.GatherGreen( {{Filter}}, position )
				: channel == 4u ? {{kind.Image}}.GatherBlue( {{Filter}}, position )
				: {{kind.Image}}.GatherAlpha( {{Filter}}, position );
			return {{(kind.IsCube ? "texels" : $"image.z == 0u ? texels : EncloseGather( texels, position.xy, QuerySize{kind.Shape}( image, 0u ), channel, image.z )")}};
		}

		float4 Gather{{kind.Shape}}( uint3 image, {{kind.PositionType}} position, uint component )
		{
			uint channel = SelectChannel( component, image.y );
			if ( channel - 2u < 4u ) return GatherChannel{{kind.Shape}}( image, position, channel );
			return channel == 0u ? 0.0 : 1.0;
		}

		float4 GatherDepth{{kind.Shape}}( uint3 image, {{kind.PositionType}} position, float reference )
		{
			return Pass( reference, GatherChannel{{kind.Shape}}( image, position, 2u ), image.y );
		}

		float4 Compare{{kind.Shape}}( uint3 image, {{kind.PositionType}} position, float reference )
		{
			return {{(kind.IsCube
				? $"Pass( reference, {kind.Image}.SampleLevel( {Filter}, position, 0.0 ).x, image.y )"
				: $"Blend( GatherDepth{kind.Shape}( image, position, reference ), position.xy, QuerySize{kind.Shape}( image, 0u ), image.y )")}};
		}
		""";

	public static string Complete( string program )
	{
		StringBuilder text = new();
		bool[] isUsed = new bool[_helpers.Length];
		Mark( program, isUsed );
		if ( program.Contains( "Bindless::" ) || _helpers.Where( ( _, i ) => isUsed[i] ).Any( helper => helper.UsesTextures ) )
			text.Append( Bindless );
		for ( int i = 0; i < isUsed.Length; i++ )
		{
			if ( isUsed[i] )
				text.Append( _helpers[i].Text ).Append( '\n' );
		}

		return text.Append( program ).ToString();
	}

	private static void Mark( string text, bool[] isUsed )
	{
		for ( int i = 0; i < isUsed.Length; i++ )
		{
			if ( isUsed[i] || !text.Contains( _helpers[i].Call ) )
				continue;

			isUsed[i] = true;
			Mark( _helpers[i].Text, isUsed );
		}
	}
}
