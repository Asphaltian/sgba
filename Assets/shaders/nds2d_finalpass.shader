import sbox.compute.v1;
import nds2d.common;

Texture2D<float4> MainInputTexA;
Texture2D<float4> MainInputTexB;
StructuredBuffer<uint> AuxInput;
Texture2DArray<float4> Capture256Tex;
StructuredBuffer<int> ScreenSwap;

RWTexture2DArray<float4> OutputTex;

int uScaleFactor;
int uYStart;
int uYEnd;
int uScreensEnabled;
int uAuxIsCapture;
int uAuxLayer;
int uDispModeA;
int uDispModeB;
int uBrightModeA;
int uBrightModeB;
int uBrightFactorA;
int uBrightFactorB;

int3 MasterBrightness( int3 color, int brightmode, int evy )
{
	if ( brightmode == 1 )
		color += ( ( 0x3F - color ) * evy ) >> 4;
	else if ( brightmode == 2 )
		color -= ( ( color * evy ) + 0xF ) >> 4;

	return color;
}

int3 LoadColor( Texture2D<float4> tex, int2 pixel )
{
	return int3( tex.Load( int3( pixel, 0 ) ).rgb * 255.0 + 0.5 ) >> 2;
}

int3 LoadAuxInput( int2 pixel, int2 native )
{
	if ( uAuxIsCapture != 0 )
		return int3( Capture256Tex.Load( int4( pixel, uAuxLayer, 0 ) ).rgb * 255.0 + 0.5 ) >> 2;

	int col = (int)LoadU16( AuxInput, ( native.y * 256 ) + native.x );
	return int3( ( col << 1 ) & 0x3E, ( col >> 4 ) & 0x3E, ( col >> 9 ) & 0x3E );
}

[numthreads( 8, 8, 1 )]
[shader( "compute" )]
void MainCs( uint3 id : SV_DispatchThreadID )
{
	int2 pixel = int2( id.xy ) + int2( 0, uYStart * uScaleFactor );
	if ( pixel.x >= 256 * uScaleFactor || pixel.y >= uYEnd * uScaleFactor )
		return;

	if ( uScreensEnabled == 0 )
	{
		OutputTex[int3( pixel, 0 )] = float4( 0, 0, 0, 1 );
		OutputTex[int3( pixel, 1 )] = float4( 0, 0, 0, 1 );
		return;
	}

	int2 native = pixel / uScaleFactor;

	int3 outputMain = int3( 63, 63, 63 );
	if ( uDispModeA == 1 )
		outputMain = LoadColor( MainInputTexA, pixel );
	else if ( uDispModeA >= 2 )
		outputMain = LoadAuxInput( pixel, native );

	int3 outputSub = int3( 63, 63, 63 );
	if ( uDispModeB != 0 )
		outputSub = LoadColor( MainInputTexB, pixel );

	if ( uDispModeA != 0 )
		outputMain = MasterBrightness( outputMain, uBrightModeA, uBrightFactorA );
	if ( uDispModeB != 0 )
		outputSub = MasterBrightness( outputSub, uBrightModeB, uBrightFactorB );

	outputMain = ( outputMain << 2 ) | ( outputMain >> 6 );
	outputSub = ( outputSub << 2 ) | ( outputSub >> 6 );

	float4 mainColor = float4( float3( outputMain ) / 255.0, 1.0 );
	float4 subColor = float4( float3( outputSub ) / 255.0, 1.0 );
	bool swapped = ScreenSwap[native.y] != 0;

	OutputTex[int3( pixel, 0 )] = swapped ? mainColor : subColor;
	OutputTex[int3( pixel, 1 )] = swapped ? subColor : mainColor;
}
