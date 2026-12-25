using System.Text;

namespace Emulotl.Switch;

public static class ShaderLibrary
{
	private static readonly string Helpers = $$"""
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

		float2 Shift( Texture2D image, float2 position, int2 offset, float level )
		{
			uint width, height, levels;
			image.GetDimensions( uint(level), width, height, levels );
			return position + float2( offset ) / float2( width, height );
		}

		float2 Shift( Texture2DArray image, float2 position, int2 offset, float level )
		{
			uint width, height, layers, levels;
			image.GetDimensions( uint(level), width, height, layers, levels );
			return position + float2( offset ) / float2( width, height );
		}

		float3 Shift( Texture3D image, float3 position, int3 offset, float level )
		{
			uint width, height, depth, levels;
			image.GetDimensions( uint(level), width, height, depth, levels );
			return position + float3( offset ) / float3( width, height, depth );
		}

		float4 Pass( float reference, float4 depth, uint state )
		{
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

		float Blend( float4 passed, float2 position, uint width, uint height, uint state )
		{
			float2 weight = (state & 0x8000000u) != 0u ? frac( position * float2( width, height ) - 0.5 ) : step( 0.5, frac( position * float2( width, height ) - 0.5 ) );
			return lerp( lerp( passed.w, passed.z, weight.x ), lerp( passed.x, passed.y, weight.x ), weight.y );
		}

		float4 GatherCompare( Texture2D image, SamplerState filter, float2 position, float reference, uint state )
		{
			return Pass( reference, image.GatherRed( filter, position ), state );
		}

		float4 GatherCompare( Texture2DArray image, SamplerState filter, float3 position, float reference, uint state )
		{
			return Pass( reference, image.GatherRed( filter, position ), state );
		}

		float4 GatherCompare( TextureCube image, SamplerState filter, float3 position, float reference, uint state )
		{
			return Pass( reference, image.GatherRed( filter, position ), state );
		}

		float4 Compare( Texture2D image, SamplerState filter, float2 position, float reference, uint state )
		{
			uint width, height;
			image.GetDimensions( width, height );
			return Blend( GatherCompare( image, filter, position, reference, state ), position, width, height, state );
		}

		float4 Compare( Texture2DArray image, SamplerState filter, float3 position, float reference, uint state )
		{
			uint width, height, layers;
			image.GetDimensions( width, height, layers );
			return Blend( GatherCompare( image, filter, position, reference, state ), position.xy, width, height, state );
		}

		float4 Compare( TextureCube image, SamplerState filter, float3 position, float reference, uint state )
		{
			return Pass( reference, image.SampleLevel( filter, position, 0.0 ).x, state );
		}

		float4 Compare( TextureCubeArray image, SamplerState filter, float4 position, float reference, uint state )
		{
			return Pass( reference, image.SampleLevel( filter, position, 0.0 ).x, state );
		}

		uint SelectChannel( uint component, uint state ) { return (state >> (12u + component * 3u)) & 7u; }

		float4 GatherComponent( Texture2D image, SamplerState filter, float2 position, uint component, uint state )
		{
			switch ( SelectChannel( component, state ) )
			{
				case 2u: return image.GatherRed( filter, position );
				case 3u: return image.GatherGreen( filter, position );
				case 4u: return image.GatherBlue( filter, position );
				case 5u: return image.GatherAlpha( filter, position );
				case 0u: return 0.0;
				default: return 1.0;
			}
		}

		float4 GatherComponent( Texture2DArray image, SamplerState filter, float3 position, uint component, uint state )
		{
			switch ( SelectChannel( component, state ) )
			{
				case 2u: return image.GatherRed( filter, position );
				case 3u: return image.GatherGreen( filter, position );
				case 4u: return image.GatherBlue( filter, position );
				case 5u: return image.GatherAlpha( filter, position );
				case 0u: return 0.0;
				default: return 1.0;
			}
		}

		float4 GatherComponent( TextureCube image, SamplerState filter, float3 position, uint component, uint state )
		{
			switch ( SelectChannel( component, state ) )
			{
				case 2u: return image.GatherRed( filter, position );
				case 3u: return image.GatherGreen( filter, position );
				case 4u: return image.GatherBlue( filter, position );
				case 5u: return image.GatherAlpha( filter, position );
				case 0u: return 0.0;
				default: return 1.0;
			}
		}

		uint2 GetSampleBits( uint state ) { return uint2( ((state >> 29) + 1u) >> 1, state >> 30 ); }

		int2 SelectSample( int2 position, uint index, uint state )
		{
			uint2 bits = GetSampleBits( state );
			return (position << int2( bits )) + int2( int(index & ((1u << bits.x) - 1u)), int(index >> bits.x) );
		}

		uint4 CountPixels( uint4 size, uint state )
		{
			return uint4( size.xy >> GetSampleBits( state ), size.zw );
		}

		uint4 QuerySize( Texture2D image, uint level )
		{
			uint width, height, levels;
			image.GetDimensions( level, width, height, levels );
			return uint4( width, height, 0u, levels );
		}

		uint4 QuerySize( Texture2DArray image, uint level )
		{
			uint width, height, layers, levels;
			image.GetDimensions( level, width, height, layers, levels );
			return uint4( width, height, layers, levels );
		}

		uint4 QuerySize( Texture3D image, uint level )
		{
			uint width, height, depth, levels;
			image.GetDimensions( level, width, height, depth, levels );
			return uint4( width, height, depth, levels );
		}

		uint4 QuerySize( TextureCube image, uint level )
		{
			uint width, height, levels;
			image.GetDimensions( level, width, height, levels );
			return uint4( width, height, 0u, levels );
		}

		uint ReadBytes( uint address )
		{
			uint shift = (address & 3u) * 8u;
			uint word = Heap[address >> 2];
			return shift == 0u ? word : (word >> shift) | (Heap[(address >> 2) + 1u] << (32u - shift));
		}

		uint ReadUniform( uint start, uint at )
		{
			return at < {{TranslatedShader.UniformLimit}}u ? Heap[start + at] : 0u;
		}

		uint ReadStorage( uint2 storage, uint at )
		{
			return at < storage.y ? Heap[storage.x + at] : 0u;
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
	private const string Bindless = "ExternalDescriptorSet g_globalLateBoundBindlessSet Slot 1;\n#include \"sbox/classes/bindless.slangh\"\n";

	public const string DrawHeader = Header + "Mode( Forward );\nStructuredBuffer<uint> Heap < Attribute( \"Heap\" ); >;\n";
	public const string ComputeHeader = Header + "RWStructuredBuffer<uint> Heap < Attribute( \"Heap\" ); >;\n";

	private static readonly LibraryFunction[] _helpers = Helpers.ReplaceLineEndings( "\n" )
		.Split( "\n\n", StringSplitOptions.RemoveEmptyEntries )
		.Select( text => new LibraryFunction( text ) )
		.ToArray();

	private sealed class LibraryFunction
	{
		public string Text { get; }
		public string Call { get; }

		public LibraryFunction( string text )
		{
			int end = text.IndexOf( '(' );
			int start = text.LastIndexOf( ' ', end ) + 1;
			Text = text;
			Call = text[start..(end + 1)];
		}
	}

	public static string Complete( string program )
	{
		StringBuilder text = new( program.Contains( "Bindless::" ) ? Bindless : "" );
		bool[] isUsed = new bool[_helpers.Length];
		Mark( program, isUsed );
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
