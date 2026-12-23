import sbox.compute.v1;

[Sampler( Filter.Point, Address.Clamp )] SamplerState PointClamp;

float4 OutputSize;
float4 OriginalSize;
float4 SourceSize;
float response_time = 0.333;

Texture2D<float4> Source;
Texture2D<float4> OriginalHistory1;
Texture2D<float4> OriginalHistory2;
Texture2D<float4> OriginalHistory3;
Texture2D<float4> OriginalHistory4;
Texture2D<float4> OriginalHistory5;
Texture2D<float4> OriginalHistory6;
Texture2D<float4> OriginalHistory7;
RWTexture2D<float4> OutputTex;

[numthreads( 8, 8, 1 )]
[shader( "compute" )]
void MainCs( uint3 id : SV_DispatchThreadID )
{
	if ( id.x >= (uint)OutputSize.x || id.y >= (uint)OutputSize.y )
		return;

	float2 vTexCoord = ( float2( id.xy ) + 0.5 ) / OutputSize.xy;
	float3 input_rgb = Source.SampleLevel( PointClamp, vTexCoord, 0 ).rgb;
	input_rgb += ( OriginalHistory1.SampleLevel( PointClamp, vTexCoord, 0 ).rgb - input_rgb ) * response_time;
	input_rgb += ( OriginalHistory2.SampleLevel( PointClamp, vTexCoord, 0 ).rgb - input_rgb ) * pow( response_time, 2.0 );
	input_rgb += ( OriginalHistory3.SampleLevel( PointClamp, vTexCoord, 0 ).rgb - input_rgb ) * pow( response_time, 3.0 );
	input_rgb += ( OriginalHistory4.SampleLevel( PointClamp, vTexCoord, 0 ).rgb - input_rgb ) * pow( response_time, 4.0 );
	input_rgb += ( OriginalHistory5.SampleLevel( PointClamp, vTexCoord, 0 ).rgb - input_rgb ) * pow( response_time, 5.0 );
	input_rgb += ( OriginalHistory6.SampleLevel( PointClamp, vTexCoord, 0 ).rgb - input_rgb ) * pow( response_time, 6.0 );
	input_rgb += ( OriginalHistory7.SampleLevel( PointClamp, vTexCoord, 0 ).rgb - input_rgb ) * pow( response_time, 7.0 );

	OutputTex[id.xy] = float4( input_rgb, 0.0 );
}
