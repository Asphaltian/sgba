import sbox.compute.v1;
import nds2d.common;

Texture2D<float4> InputTexA;
StructuredBuffer<uint> AuxInput;
Texture2D<float4> CaptureCopy;
StructuredBuffer<int> SrcAOffset;

RWTexture2DArray<float4> CaptureOut128;
RWTexture2DArray<float4> CaptureOut256;

int uScaleFactor;
int uYStart;
int uYEnd;
int uWidth;
int uBufferHeight;
int uDstLayer;
int uDstOffset;
int uDstMode;
int uSrcALayer;
int uSrcBType;
int uSrcBLayer;
int uSrcBOffset;
int uEVA;
int uEVB;

static const int SrcB_AuxInput = 0;
static const int SrcB_Capture = 1;

int4 LoadSourceA( int2 pixel, int ln )
{
	if ( uSrcALayer == 1 )
		pixel.x += SrcAOffset[ln] * uScaleFactor;

	if ( pixel.x < 0 || pixel.x >= 256 * uScaleFactor )
		return int4( 0, 0, 0, 0 );

	return int4( InputTexA.Load( int3( pixel, 0 ) ) * 255.0 + 0.5 );
}

int4 LoadSourceB( int2 pixel )
{
	pixel.y = ( pixel.y + ( uSrcBOffset * uScaleFactor ) ) % ( 256 * uScaleFactor );

	if ( uSrcBType == SrcB_AuxInput )
	{
		int2 native = pixel / uScaleFactor;
		int col = (int)LoadU16( AuxInput, ( native.y * 256 ) + native.x );
		return int4( ( col & 0x1F ) << 3, ( ( col >> 5 ) & 0x1F ) << 3, ( ( col >> 10 ) & 0x1F ) << 3, ( col >> 15 ) * 248 );
	}

	if ( uSrcBType == SrcB_Capture )
		return int4( CaptureOut256[int3( pixel, uSrcBLayer )] * 255.0 + 0.5 );

	return int4( CaptureCopy.Load( int3( pixel, 0 ) ) * 255.0 + 0.5 );
}

[numthreads( 8, 8, 1 )]
[shader( "compute" )]
void MainCs( uint3 id : SV_DispatchThreadID )
{
	int2 pixel = int2( id.xy ) + int2( 0, uYStart * uScaleFactor );
	if ( pixel.x >= uWidth * uScaleFactor || pixel.y >= uYEnd * uScaleFactor )
		return;

	int ln = pixel.y / uScaleFactor;

	int4 result;
	if ( uDstMode == 0 )
	{
		result = LoadSourceA( pixel, ln );
	}
	else if ( uDstMode == 1 )
	{
		result = LoadSourceB( pixel );
	}
	else
	{
		int4 srcA = LoadSourceA( pixel, ln ) >> 3;
		int4 srcB = LoadSourceB( pixel ) >> 3;

		int aa = srcA.a > 0 ? 1 : 0;
		int ab = srcB.a > 0 ? 1 : 0;

		result.rgb = ( ( srcA.rgb * aa * uEVA ) + ( srcB.rgb * ab * uEVB ) + 0x8 ) >> 4;
		result.rgb = min( result.rgb, 0x1F ) << 3;
		result.a = ( uEVA > 0 ? aa : 0 ) | ( uEVB > 0 ? ab : 0 );
	}

	float4 color = float4( float3( result.rgb ) / 255.0, result.a > 0 ? 1.0 : 0.0 );
	int3 target = int3( pixel.x, ( pixel.y + ( uDstOffset * uScaleFactor ) ) % ( uBufferHeight * uScaleFactor ), uDstLayer );

	if ( uWidth == 128 )
		CaptureOut128[target] = color;
	else
		CaptureOut256[target] = color;
}
