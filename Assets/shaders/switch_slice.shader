import sbox.compute.v1;

[Specialized] int uShape;

Texture2D<float4> Source;
Texture2DMS<float4> Samples;
Texture2D<uint> Image;
RWTexture2D<float4> Plane;
RWTexture2DArray<float4> Planes;
RWTexture3D<float4> Volume;

int uSlice;
int uWidth;
int uHeight;
int uSamples;
int uHostSamples;
int uIsImage;

float4 Load( int2 texel )
{
	if ( uIsImage != 0 )
		return asfloat( Image.Load( int3( texel, 0 ) ) );
	if ( uSamples == 0 )
		return Source.Load( int3( texel, 0 ) );

	int2 bits = int2( (uSamples + 1) >> 1, uSamples >> 1 );
	int2 place = texel & (int2( 1, 1 ) << bits) - 1;
	return Samples.Load( texel >> bits, ((place.y << bits.x) + place.x) * uHostSamples >> uSamples );
}

[numthreads( 8, 8, 1 )]
[shader( "compute" )]
void MainCs( uint3 id : SV_DispatchThreadID )
{
	if ( id.x >= uWidth || id.y >= uHeight )
		return;

	float4 texel = Load( int2( id.xy ) );
	if ( uShape == 0 )
		Plane[id.xy] = texel;
	else if ( uShape == 1 )
		Planes[uint3( id.xy, uSlice )] = texel;
	else
		Volume[uint3( id.xy, uSlice )] = texel;
}
