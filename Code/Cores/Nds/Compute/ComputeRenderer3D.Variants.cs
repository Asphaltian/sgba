namespace Emulotl.Nds;

public sealed partial class ComputeRenderer3D
{
	private const int MaxVariants = 256;
	private const int NoTexture = 0;
	private const int Capture128Texture = -1;
	private const int Capture256Texture = -2;

	private readonly RenderVariant[] _variants = new RenderVariant[MaxVariants];
	private readonly uint[] _captureLastVariant = new uint[16];
	private readonly int[] _captureInfo = new int[16];
	private int _numVariants;
	private int _prevVariant;
	private int _prevTexLayer;

	private void ResetVariants()
	{
		_numVariants = 0;
		_prevVariant = 0;
		_prevTexLayer = 0;
		Array.Clear( _captureLastVariant );
	}

	private void AssignVariant( int index, bool enableTextureMaps )
	{
		Polygon polygon = GPU3D.RenderPolygonRAM[index];

		if ( index == 0 || !SharesVariant( GPU3D.RenderPolygonRAM[index - 1], polygon ) )
			_prevVariant = FindVariant( polygon, enableTextureMaps );

		_renderPolygons[index].Variant = (uint)_prevVariant;
		_renderPolygons[index].TextureLayer = _prevTexLayer;
	}

	private static bool SharesVariant( Polygon previous, Polygon polygon )
	{
		return previous.TexParam == polygon.TexParam
			&& previous.TexPalette == polygon.TexPalette
			&& (previous.Attr & 0x30) == (polygon.Attr & 0x30)
			&& previous.IsShadowMask == polygon.IsShadowMask;
	}

	private int FindVariant( Polygon polygon, bool enableTextureMaps )
	{
		uint texParam = polygon.TexParam;
		uint format = (texParam >> 26) & 0x7;

		RenderVariant variant = new()
		{
			BlendMode = polygon.IsShadowMask ? 4 : (int)((polygon.Attr >> 4) & 0x3),
			Texture = NoTexture,
			Width = TextureCache.TextureWidth( texParam ),
			Height = TextureCache.TextureHeight( texParam ),
			CaptureYOffset = -1
		};

		if ( !enableTextureMaps || format == 0 )
			return FindOrAddVariant( variant );

		variant.Sampler = GetSampler( texParam );

		int capblock = format == 7 && variant.Width is 128 or 256 ? FindCaptureBlock( texParam, variant.Width, variant.Height ) : -1;
		if ( capblock != -1 )
		{
			uint texaddr = texParam & 0xFFFF;
			if ( variant.Width == 128 )
			{
				variant.Texture = Capture128Texture;
				variant.CaptureYOffset = (int)((texaddr >> 5) & 0x7F);
				_prevTexLayer = capblock;
			}
			else
			{
				variant.Texture = Capture256Texture;
				variant.CaptureYOffset = (int)((texaddr >> 6) & 0xFF);
				_prevTexLayer = capblock >> 2;
			}

			return FindOrAddVariant( variant, ref _captureLastVariant[capblock] );
		}

		TextureCache.Entry entry = Texcache.GetTexture( texParam, polygon.TexPalette );
		variant.Texture = entry.Texture;
		_prevTexLayer = entry.Layer;
		return FindOrAddVariant( variant, ref entry.LastVariant );
	}

	private static int GetSampler( uint texParam )
	{
		int wrapS = (texParam & (1 << 16)) == 0 ? 0 : (texParam & (1 << 18)) == 0 ? 1 : 2;
		int wrapT = (texParam & (1 << 17)) == 0 ? 0 : (texParam & (1 << 19)) == 0 ? 1 : 2;
		return wrapS + (wrapT * 3);
	}

	private int FindCaptureBlock( uint texParam, int width, int height )
	{
		uint address = (texParam & 0xFFFF) << 3;
		uint start = address >> 15;
		uint end = Math.Min( (address + (uint)(height * width * 2) + 0x7FFF) >> 15, 16 );

		int capblock = -1;
		for ( uint b = start; b < end; b++ )
		{
			if ( _captureInfo[b] != -1 )
				capblock = _captureInfo[b];
		}
		return capblock;
	}

	private int FindOrAddVariant( in RenderVariant variant, ref uint lastVariant )
	{
		if ( lastVariant < _numVariants && _variants[lastVariant].Matches( variant ) )
			return (int)lastVariant;

		int index = FindOrAddVariant( variant );
		lastVariant = (uint)index;
		return index;
	}

	private int FindOrAddVariant( in RenderVariant variant )
	{
		for ( int i = _numVariants - 1; i >= 0; i-- )
		{
			if ( _variants[i].Matches( variant ) )
				return i;
		}

		if ( _numVariants == MaxVariants )
			return MaxVariants - 1;

		_variants[_numVariants] = variant;
		return _numVariants++;
	}
}
