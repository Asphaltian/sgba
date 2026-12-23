import sbox.compute.v1;

Texture2DArray<float4> Source;
RWTexture2D<float4> Target;

int uSourceLayer;
int uYStart;
int uWidth;
int uHeight;

[numthreads( 8, 8, 1 )]
[shader( "compute" )]
void MainCs( uint3 id : SV_DispatchThreadID )
{
	int2 pixel = int2( id.xy ) + int2( 0, uYStart );
	if ( pixel.x >= uWidth || pixel.y >= uHeight )
		return;

	Target[pixel] = Source.Load( int4( pixel, uSourceLayer, 0 ) );
}
