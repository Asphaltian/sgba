import sbox.compute.v1;

Texture2DArray<float4> Source;
RWTexture2D<float4> Target;

int uSourceLayer;
int uScaleFactor;
int uSize;

[numthreads( 8, 8, 1 )]
[shader( "compute" )]
void MainCs( uint3 id : SV_DispatchThreadID )
{
	if ( (int)id.x >= uSize || (int)id.y >= uSize )
		return;

	int2 pixel = ( int2( id.xy ) * uScaleFactor ) + ( uScaleFactor / 2 );
	int4 col = int4( Source.Load( int4( pixel, uSourceLayer, 0 ) ) * 255.0 + 0.5 );

	Target[id.xy] = float4( float3( col.rgb >> 3 ) / 255.0, col.a > 0 ? 1.0 : 0.0 );
}
