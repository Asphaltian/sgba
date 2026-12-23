import sbox.compute.v1;
import nds3d.common;

[Specialized] int D_WBUFFER;
[Specialized] int D_TEXTURE;
[Specialized] int D_BLEND;
[Specialized] int D_SHADOWMASK;

static const int YFAC = 8;

StructuredBuffer<Polygon> RenderPolygons;
StructuredBuffer<XSpanSetup> XSpanSetups;
StructuredBuffer<uint> MetaUniform;
StructuredBuffer<uint> WorkDesc;
StructuredBuffer<uint> BinResult;

RWStructuredBuffer<uint> TileColor;
RWStructuredBuffer<uint> TileDepth;
RWStructuredBuffer<uint> TileAttr;

int TileSize;
int MaxWorkTiles;
int CurVariant;

StructuredBuffer<uint> CurrentTexture;
Texture2DArray<float4> Capture128Tex;
Texture2DArray<float4> Capture256Tex;
int TexWidth;
int TexHeight;
int TexSampler;
int TexIsCapture;
int CaptureYOffset;
int uScaleFactor;

static const uint SortedWorkOffsetStart = 1024u;

int WrapCoord( int c, int size, int mode )
{
	if ( mode == 0 )
		return clamp( c, 0, size - 1 );
	if ( mode == 1 )
		return c & ( size - 1 );
	int t = c & ( ( size << 1 ) - 1 );
	return ( t >= size ) ? ( ( ( size << 1 ) - 1 ) - t ) : t;
}

float WrapUV( float c, int mode )
{
	if ( mode == 0 )
		return saturate( c );
	if ( mode == 1 )
		return frac( c );
	float t = c - ( 2.0 * floor( c * 0.5 ) );
	return ( t >= 1.0 ) ? ( 2.0 - t ) : t;
}

uint4 SampleCapture( float2 uv, int layer )
{
	uv.y += float( CaptureYOffset ) / float( TexHeight );
	uv = float2( WrapUV( uv.x, TexSampler % 3 ), WrapUV( uv.y, TexSampler / 3 ) );

	int size = ( TexIsCapture == 1 ? 128 : 256 ) * uScaleFactor;
	int2 texel = min( int2( uv * float( size ) ), size - 1 );
	float4 col = TexIsCapture == 1
		? Capture128Tex.Load( int4( texel, layer, 0 ) )
		: Capture256Tex.Load( int4( texel, layer, 0 ) );
	return uint4( col * float4( 63.0, 63.0, 63.0, 31.0 ) );
}

uint4 SampleTexture( int2 texel, int layer )
{
	texel.x = WrapCoord( texel.x, TexWidth, TexSampler % 3 );
	texel.y = WrapCoord( texel.y, TexHeight, TexSampler / 3 );

	uint packed = CurrentTexture[( ( layer * TexHeight ) + texel.y ) * TexWidth + texel.x];
	return uint4( packed & 0xFFu, ( packed >> 8 ) & 0xFFu, ( packed >> 16 ) & 0xFFu, ( packed >> 24 ) & 0xFFu );
}

int CalcYFactorX( XSpanSetup span, int x )
{
	x -= span.X0;
	if ( span.X0 != span.X1 )
	{
		uint numLo = uint( x ) * uint( span.W0 );
		uint numHi = 0u;
		numHi |= numLo >> (32u - YFAC);
		numLo <<= YFAC;

		uint den = uint( x ) * uint( span.W0 ) + uint( span.X1 - span.X0 - x ) * uint( span.W1 );

		if ( den == 0u )
			return 0;
		return int( Div64_32_32( numHi, numLo, den ) );
	}
	return 0;
}

[numthreads( 8, 8, 1 )]
[shader( "compute" )]
void MainCs( uint3 groupId : SV_GroupID, uint3 localId : SV_GroupThreadID )
{
	uint workIdx = groupId.z;
	uint sortedBase = uint( MaxWorkTiles ) + BinResult[SortedWorkOffsetStart + uint( CurVariant )] + workIdx;
	uint descX = WorkDesc[sortedBase * 2u + 0u];
	uint descY = WorkDesc[sortedBase * 2u + 1u];

	Polygon polygon = RenderPolygons[descY & 0x7FFu];
	int2 tilePos = int2( int( descX & 0xFFFFu ), int( descX >> 16 ) );
	int tileIdx = int( (descY >> 11) & 0x1FFFFFu );

	for ( int sy = 0; sy < TileSize; sy += 8 )
	for ( int sx = 0; sx < TileSize; sx += 8 )
	{
		int2 lp = int2( int( localId.x ) + sx, int( localId.y ) + sy );
		int2 position = tilePos + lp;
		int tileOffset = tileIdx * TileSize * TileSize + TileSize * lp.y + lp.x;
		uint color = 0u;
		if ( position.y >= polygon.YTop && position.y < polygon.YBot )
		{
			XSpanSetup xspan = XSpanSetups[polygon.FirstXSpan + (position.y - polygon.YTop)];

			bool insideLeftEdge = position.x < xspan.InsideStart;
			bool insideRightEdge = position.x >= xspan.InsideEnd;
			bool insidePolygonInside = !insideLeftEdge && !insideRightEdge;

			if ( position.x >= xspan.X0 && position.x < xspan.X1
				&& ((insideLeftEdge && (xspan.Flags & XSpanSetup_FillLeft) != 0u)
					|| (insideRightEdge && (xspan.Flags & XSpanSetup_FillRight) != 0u)
					|| (insidePolygonInside && (xspan.Flags & XSpanSetup_FillInside) != 0u)) )
			{
				uint attr = 0u;
				if ( position.y == polygon.YTop )
					attr |= 0x4u;
				else if ( position.y == polygon.YBot - 1 )
					attr |= 0x8u;

				if ( insideLeftEdge )
				{
					attr |= 0x1u;
					int cov = xspan.EdgeCovL;
					if ( cov < 0 )
					{
						int xcov = xspan.CovLInitial + (xspan.EdgeCovL & 0x3FF) * (position.x - xspan.X0);
						cov = min( xcov >> 5, 31 );
					}
					attr |= uint( cov ) << 8;
				}
				else if ( insideRightEdge )
				{
					attr |= 0x2u;
					int cov = xspan.EdgeCovR;
					if ( cov < 0 )
					{
						int xcov = xspan.CovRInitial + (xspan.EdgeCovR & 0x3FF) * (position.x - xspan.InsideEnd);
						cov = max( 0x1F - (xcov >> 5), 0 );
					}
					attr |= uint( cov ) << 8;
				}

				uint z;
				int u;
				int v;
				int vr;
				int vg;
				int vb;

				if ( xspan.X0 == xspan.X1 )
				{
					z = uint( xspan.Z0 );
					u = xspan.TexcoordU0;
					v = xspan.TexcoordV0;
					vr = xspan.ColorR0;
					vg = xspan.ColorG0;
					vb = xspan.ColorB0;
				}
				else
				{
					int ifactor = CalcYFactorX( xspan, position.x );
					int idiff = xspan.X1 - xspan.X0;
					int i = position.x - xspan.X0;

					if ( D_WBUFFER != 0 )
						z = InterpolateZWBuffer( xspan.Z0, xspan.Z1, ifactor, YFAC );
					else
						z = InterpolateZZBuffer( xspan.Z0, xspan.Z1, i, xspan.XRecip, idiff, false );

					if ( (xspan.Flags & XSpanSetup_Linear) == 0u )
					{
						u = InterpolateAttrPersp( xspan.TexcoordU0, xspan.TexcoordU1, ifactor, YFAC );
						v = InterpolateAttrPersp( xspan.TexcoordV0, xspan.TexcoordV1, ifactor, YFAC );
						vr = InterpolateAttrPersp( xspan.ColorR0, xspan.ColorR1, ifactor, YFAC );
						vg = InterpolateAttrPersp( xspan.ColorG0, xspan.ColorG1, ifactor, YFAC );
						vb = InterpolateAttrPersp( xspan.ColorB0, xspan.ColorB1, ifactor, YFAC );
					}
					else
					{
						u = InterpolateAttrLinear( xspan.TexcoordU0, xspan.TexcoordU1, i, xspan.XRecip, idiff, true );
						v = InterpolateAttrLinear( xspan.TexcoordV0, xspan.TexcoordV1, i, xspan.XRecip, idiff, true );
						vr = InterpolateAttrLinear( xspan.ColorR0, xspan.ColorR1, i, xspan.XRecip, idiff, true );
						vg = InterpolateAttrLinear( xspan.ColorG0, xspan.ColorG1, i, xspan.XRecip, idiff, true );
						vb = InterpolateAttrLinear( xspan.ColorB0, xspan.ColorB1, i, xspan.XRecip, idiff, true );
					}
				}

				if ( D_SHADOWMASK != 0 )
				{
					color = 0xFFFFFFFFu;
					TileDepth[tileOffset] = z;
				}
				else
				{
					vr >>= 3;
					vg >>= 3;
					vb >>= 3;

					uint r;
					uint g;
					uint b;
					uint a = 0u;
					uint polyalpha = (polygon.Attr >> 16) & 0x1Fu;

					if ( D_BLEND == 2 )
					{
						uint tooncolorM = MetaUniform[4u + uint( vr >> 1 ) * 4u];
						vr = int( tooncolorM & 0xFFu );
						vg = int( (tooncolorM >> 8) & 0xFFu );
						vb = int( (tooncolorM >> 16) & 0xFFu );
					}
					if ( D_BLEND == 3 )
					{
						vg = vr;
						vb = vr;
					}

					if ( D_TEXTURE == 0 )
						a = polyalpha;
					r = uint( vr );
					g = uint( vg );
					b = uint( vb );

					if ( D_TEXTURE != 0 )
					{
						uint4 texcolor;
						if ( TexIsCapture != 0 )
							texcolor = SampleCapture( float2( u, v ) / float2( TexWidth * 16, TexHeight * 16 ), int( polygon.TextureLayer ) );
						else
							texcolor = SampleTexture( int2( u, v ) >> 4, int( polygon.TextureLayer ) );

						if ( D_BLEND == 1 )
						{
							if ( texcolor.a == 31u )
							{
								r = texcolor.r;
								g = texcolor.g;
								b = texcolor.b;
							}
							else if ( texcolor.a > 0u )
							{
								r = ((texcolor.r * texcolor.a) + (uint( vr ) * (31u - texcolor.a))) >> 5;
								g = ((texcolor.g * texcolor.a) + (uint( vg ) * (31u - texcolor.a))) >> 5;
								b = ((texcolor.b * texcolor.a) + (uint( vb ) * (31u - texcolor.a))) >> 5;
							}
							a = polyalpha;
						}
						else
						{
							r = ((texcolor.r + 1u) * (uint( vr ) + 1u) - 1u) >> 6;
							g = ((texcolor.g + 1u) * (uint( vg ) + 1u) - 1u) >> 6;
							b = ((texcolor.b + 1u) * (uint( vb ) + 1u) - 1u) >> 6;
							a = ((texcolor.a + 1u) * (polyalpha + 1u) - 1u) >> 5;
						}
					}

					if ( D_BLEND == 3 )
					{
						uint tooncolorH = MetaUniform[4u + uint( vr >> 1 ) * 4u];
						r = min( r + (tooncolorH & 0xFFu), 63u );
						g = min( g + ((tooncolorH >> 8) & 0xFFu), 63u );
						b = min( b + ((tooncolorH >> 16) & 0xFFu), 63u );
					}

					if ( polyalpha == 0u )
						a = 31u;

					uint alphaRef = MetaUniform[2];
					if ( a > alphaRef )
					{
						color = r | (g << 8) | (b << 16) | (a << 24);
						TileDepth[tileOffset] = z;
						TileAttr[tileOffset] = attr;
					}
				}
			}
		}

		TileColor[tileOffset] = color;
	}
}
