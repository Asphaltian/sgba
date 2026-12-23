import sbox.compute.v1;

Texture2D<float4> Source;
RWTexture2D<float4> Target;

int uScaleFactor;

[numthreads( 8, 8, 1 )]
[shader( "compute" )]
void MainCs( uint3 id : SV_DispatchThreadID )
{
	float3 color = 0.0;
	for ( int y = 0; y < uScaleFactor; y++ )
	{
		for ( int x = 0; x < uScaleFactor; x++ )
			color += Source.Load( int3( int2( id.xy ) * uScaleFactor + int2( x, y ), 0 ) ).rgb;
	}

	Target[id.xy] = float4( color / ( uScaleFactor * uScaleFactor ), 1.0 );
}
