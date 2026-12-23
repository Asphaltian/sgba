import sbox.compute.v1;
import nds2d.common;

Texture2D<float4> SpriteTex;
Texture2DArray<float4> Capture256Tex;
StructuredBuffer<sOAM> OAMConfig;
StructuredBuffer<int4> Rotscale;
StructuredBuffer<int> MosaicLine;

RWTexture2D<float4> OBJColor;
RWTexture2D<float4> OBJFlags;

int uScaleFactor;
int uYStart;
int uYEnd;
int uNumSprites;
int uWindowEnable;
int uUseMosaic;

bool GetSpriteCoord( sOAM spr, float2 position, out float2 coord )
{
	coord = float2( 0, 0 );

	float2 bound = float2( spr.BoundSizeX, spr.BoundSizeY );
	float2 rel = position - float2( spr.PositionX, spr.PositionY );
	if ( rel.x < 0.0 || rel.x >= bound.x )
		return false;

	if ( rel.y < 0.0 || rel.y >= bound.y )
	{
		rel.y = position.y - float( spr.PositionY & 0xFF );
		if ( rel.y < 0.0 || rel.y >= bound.y )
			return false;
	}

	bool rotated = spr.Rotscale != -1;
	if ( rotated )
	{
		coord = rel - ( bound / 2.0 );
	}
	else
	{
		coord.x = spr.FlipX != 0 ? bound.x - rel.x : rel.x;
		coord.y = spr.FlipY != 0 ? bound.y - rel.y : rel.y;
	}

	if ( spr.Mosaic != 0 )
	{
		int ln = int( position.y );
		float ymin = rotated ? -float( spr.SizeY ) / 2.0 : 0.0;
		float mosy = coord.y - float( ln - MosaicLine[ln] );
		if ( coord.y >= ymin )
			coord.y = max( mosy, ymin );
	}

	if ( rotated )
	{
		float2 size = float2( spr.SizeX, spr.SizeY );
		float4 rs = float4( Rotscale[spr.Rotscale] ) / 256.0;
		coord = float2( dot( coord, rs.xy ), dot( coord, rs.zw ) ) + ( size / 2.0 );
		if ( any( coord < 0.0 ) || any( coord >= size ) )
			return false;
	}

	return true;
}

float4 SampleCapture( float2 coord, float size, int layer )
{
	int2 texel = int2( frac( coord / size ) * float( 256 * uScaleFactor ) );
	return Capture256Tex.Load( int4( texel, clamp( layer, 0, 3 ), 0 ) );
}

float4 GetSpriteColor( int index, sOAM spr, float2 coord )
{
	if ( spr.Type == 3 )
		return SampleCapture( coord + float2( spr.TileOffset >> 1, spr.TileOffset >> 8 ), 128.0, spr.TileStride );
	if ( spr.Type == 4 )
		return SampleCapture( coord + float2( spr.TileOffset >> 1, spr.TileOffset >> 9 ), 256.0, spr.TileStride );

	int2 basecoord = int2( ( index & 0xF ) * 64, ( index >> 4 ) * 64 );
	return SpriteTex.Load( int3( basecoord + int2( coord ), 0 ) );
}

[numthreads( 8, 8, 1 )]
[shader( "compute" )]
void MainCs( uint3 id : SV_DispatchThreadID )
{
	int2 pixel = int2( id.xy ) + int2( 0, uYStart * uScaleFactor );
	if ( pixel.x >= 256 * uScaleFactor || pixel.y >= uYEnd * uScaleFactor )
		return;

	float2 position = ( float2( pixel ) + 0.5 ) / float( uScaleFactor );

	float4 color = float4( 0, 0, 0, 0 );
	float4 flags = float4( 0, 0, 0, 0 );
	float4 opaqueFlags = float4( 0, 0, 0, 0 );
	int bestPriority = 0x7FFFFFFF;
	bool window = false;

	for ( int i = 0; i < uNumSprites; i++ )
	{
		sOAM spr = OAMConfig[i];

		bool isWindow = spr.OBJMode == 2;
		if ( isWindow && ( uWindowEnable == 0 || window ) )
			continue;

		int priority = ( spr.BGPrio * 128 ) + i;
		if ( !isWindow && uUseMosaic == 0 && priority >= bestPriority )
			continue;

		float2 coord;
		if ( !GetSpriteCoord( spr, position, coord ) )
			continue;

		float mosaic = spr.Mosaic != 0 ? 1.0 : 0.0;
		float bgprio = float( spr.BGPrio ) / 255.0;

		if ( !isWindow && uUseMosaic != 0 )
			flags = float4( 0, mosaic, 0, bgprio );

		if ( !isWindow && priority >= bestPriority )
			continue;

		float4 col = GetSpriteColor( i, spr, coord );
		if ( col.a == 0.0 )
			continue;

		if ( isWindow )
		{
			window = true;
			continue;
		}

		float blend = 0.0;
		if ( spr.OBJMode == 1 )
		{
			blend = 1.0 / 255.0;
		}
		else if ( spr.OBJMode == 3 )
		{
			col.a = float( spr.PalOffset ) / 31.0;
			blend = 2.0 / 255.0;
		}

		bestPriority = priority;
		color = col;
		opaqueFlags = float4( blend, mosaic, 0, bgprio );
	}

	if ( bestPriority != 0x7FFFFFFF )
		flags = opaqueFlags;
	flags.b = window ? 1.0 : 0.0;

	OBJColor[pixel] = color;
	OBJFlags[pixel] = flags;
}
