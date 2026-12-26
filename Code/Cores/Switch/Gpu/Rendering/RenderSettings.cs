using System.Globalization;
using System.Text;

namespace Emulotl.Switch;

public readonly record struct RenderSettings
{
	public const uint CullBits = 3;
	public const uint WireframeBit = 1 << 2;
	public const uint DepthClampBit = 1 << 4;
	public const uint CoverageBit = 1 << 15;
	public const uint RasterBits = CullBits | ShaderBits;
	public const uint AllChannels = 15;

	private const uint ShaderBits = WireframeBit | DepthClampBit | CoverageBit;
	private const uint Enabled = 1;
	private const uint DepthWrite = 1 << 1;
	private const int DepthFunction = 4;
	private const uint Equal = 2;
	private const uint LessOrEqual = 3;
	private const uint AlwaysWithoutWrite = 7 << DepthFunction;
	private const uint AlwaysKeep = 7 << 12;
	private const string FloatFormat = "0.0################";

	public uint Raster { get; init; }
	public uint ColorMask { get; init; }
	public uint Blend { get; init; }
	public uint Depth { get; init; }
	public uint Stencil { get; init; }
	public uint StencilFront { get; init; }
	public uint StencilBack { get; init; }
	public int DepthBias { get; init; }
	public float SlopeBias { get; init; }
	public float BiasLimit { get; init; }

	public uint ShaderRaster => Raster & ShaderBits;

	public RenderSettings Simplify()
	{
		bool usesDepth = (Depth & Enabled) != 0 && (Depth & ~Enabled) != AlwaysWithoutWrite;
		bool usesStencil = (Stencil & Enabled) != 0 && (StencilFront != AlwaysKeep || StencilBack != AlwaysKeep);
		return this with
		{
			Depth = usesDepth ? Depth : 0,
			DepthBias = usesDepth ? DepthBias : 0,
			SlopeBias = usesDepth ? SlopeBias + 0f : 0f,
			BiasLimit = usesDepth ? BiasLimit + 0f : 0f,
			Blend = ColorMask == 0 ? 0 : Blend,
			Stencil = usesStencil ? Stencil : 0,
			StencilFront = usesStencil ? StencilFront : 0,
			StencilBack = usesStencil ? StencilBack : 0,
		};
	}

	public RenderSettings ForInterpreter() => this with
	{
		Raster = Raster & ~CullBits,
		DepthBias = SlopeBias == 0f ? 0 : DepthBias,
		BiasLimit = SlopeBias == 0f ? 0f : BiasLimit,
	};

	public IEnumerable<RenderSettings> GetFamily()
	{
		yield return this;
		if ( (Blend & Enabled) != 0 || (Depth & Enabled) == 0 || (Depth >> DepthFunction) is not (Equal or LessOrEqual) )
			yield break;

		yield return this with { Depth = Enabled | Equal << DepthFunction };
		yield return this with { Depth = Enabled | DepthWrite | Equal << DepthFunction };
		yield return this with { Depth = Enabled | LessOrEqual << DepthFunction };
		yield return this with { Depth = Enabled | DepthWrite | LessOrEqual << DepthFunction };
	}

	public string Describe()
	{
		StringBuilder text = new();
		Set( text, "CullMode", Raster & CullBits );
		Set( text, "FillMode", (Raster & WireframeBit) != 0 ? 1u : 0 );
		Set( text, "DepthClipEnable", (Raster & DepthClampBit) != 0 ? 0 : 1u );
		Set( text, "AlphaToCoverageEnable", (Raster & CoverageBit) != 0 ? 1u : 0 );
		text.Append( CultureInfo.InvariantCulture, $"RenderState( DepthBias, {DepthBias} );\n" );
		text.Append( CultureInfo.InvariantCulture, $"RenderState( SlopeScaleDepthBias, {SlopeBias.ToString( FloatFormat, CultureInfo.InvariantCulture )} );\n" );
		text.Append( CultureInfo.InvariantCulture, $"RenderState( DepthBiasClamp, {BiasLimit.ToString( FloatFormat, CultureInfo.InvariantCulture )} );\n" );
		Set( text, "DepthEnable", Depth & 1 );
		Set( text, "DepthWriteEnable", Depth >> 1 & 1 );
		Set( text, "DepthFunc", Depth >> DepthFunction & 7 );
		Set( text, "ColorWriteEnable0", ColorMask );
		DescribeStencil( text );
		DescribeBlend( text );
		return text.ToString();
	}

	private void DescribeStencil( StringBuilder text )
	{
		Set( text, "StencilEnable", Stencil & Enabled );
		if ( (Stencil & Enabled) == 0 )
			return;

		Set( text, "StencilRef", Stencil >> 8 & 0xFF );
		Set( text, "StencilReadMask", Stencil >> 16 & 0xFF );
		Set( text, "StencilWriteMask", Stencil >> 24 );
		DescribeFace( text, "", StencilFront );
		DescribeFace( text, "Back", StencilBack );
	}

	private static void DescribeFace( StringBuilder text, string prefix, uint face )
	{
		Set( text, $"{prefix}StencilFailOp", face & 7 );
		Set( text, $"{prefix}StencilDepthFailOp", face >> 4 & 7 );
		Set( text, $"{prefix}StencilPassOp", face >> 8 & 7 );
		Set( text, $"{prefix}StencilFunc", face >> 12 & 7 );
	}

	private void DescribeBlend( StringBuilder text )
	{
		Set( text, "BlendEnable", Blend & Enabled );
		if ( (Blend & Enabled) == 0 )
			return;

		Set( text, "SrcBlend", Blend >> 4 & 15 );
		Set( text, "DstBlend", Blend >> 8 & 15 );
		Set( text, "BlendOp", Blend >> 12 & 7 );
		Set( text, "SrcBlendAlpha", Blend >> 16 & 15 );
		Set( text, "DstBlendAlpha", Blend >> 20 & 15 );
		Set( text, "BlendOpAlpha", Blend >> 24 & 7 );
	}

	private static void Set( StringBuilder text, string name, uint value ) => text.Append( $"RenderState( {name}, {value} );\n" );
}
