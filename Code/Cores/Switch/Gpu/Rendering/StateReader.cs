namespace Emulotl.Switch;

public readonly record struct SurfaceBinding( ulong Address, int Width, int Height, SampleGrid Samples, SurfaceFormat Kind, ulong Size, bool HasNoAlpha );

public readonly record struct PixelRectangle( int Left, int Top, int Right, int Bottom )
{
	public bool IsEmpty => Right <= Left || Bottom <= Top;

	public PixelRectangle Intersect( in PixelRectangle other )
		=> new( Math.Max( Left, other.Left ), Math.Max( Top, other.Top ), Math.Min( Right, other.Right ), Math.Min( Bottom, other.Bottom ) );
}

public static class StateReader
{
	public const int TargetCount = 8;

	private const int FeedbackBuffers = 0xE1;
	private const int ColorTarget = 0x200;
	private const int ColorTargetStep = 0x10;
	private const int ViewportExtents = 0x300;
	private const int Scissor = 0x380;
	private const int StencilBackMasks = 0x3D5;
	private const int ColorMaskShared = 0x3E4;
	private const int DepthTarget = 0x3F8;
	private const int ScreenScissor = 0x3FD;
	private const int VertexAttributes = 0x458;
	private const int TargetControl = 0x487;
	private const int DepthTargetSize = 0x48A;
	private const int DepthTestEnable = 0x4B3;
	private const int BlendIndependent = 0x4B9;
	private const int DepthWriteEnable = 0x4BA;
	private const int AlphaTestEnable = 0x4BB;
	private const int DepthFunction = 0x4C3;
	private const int AlphaFunction = 0x4C5;
	private const int CommonBlend = 0x4CF;
	private const int BlendEnable = 0x4D8;
	private const int StencilTest = 0x4E0;
	private const int VerticalControl = 0x4EB;
	private const int ClipDistanceEnable = 0x544;
	private const int PointSize = 0x546;
	private const int DepthTargetEnable = 0x54E;
	private const int MultisampleControl = 0x54F;
	private const int DepthBiasFactor = 0x55B;
	private const int StencilBack = 0x565;
	private const int DepthBiasUnits = 0x56F;
	private const int FillBiasEnable = 0x372;
	private const int PolygonModeFront = 0x36B;
	private const int MultisampleMode = 0x574;
	private const int PointCoordinateControl = 0x581;
	private const int DepthBiasClamp = 0x61F;
	private const int InstancedFlags = 0x620;
	private const int ProgramPointSizeEnable = 0x644;
	private const int CullEnable = 0x646;
	private const int ViewVolumeClip = 0x64F;
	private const int ColorMasks = 0x680;
	private const int VertexBuffers = 0x700;
	private const uint EnabledBuffer = 1 << 12;
	private const int IndependentBlend = 0x780;
	private const int VertexBufferEnds = 0x7C0;
	private const int LayerSizeShift = 2;
	private const uint LinearLayout = 1 << 12;
	private const uint VolumeLayout = 1 << 16;
	private const uint ClampDisabled = 1 << 11;
	private const uint NegateVertical = 1;
	private const uint PointOriginTop = 4;
	private const uint FlipFaces = 1 << 4;
	private const uint AlphaToCoverage = 1;
	private const uint AlphaToOne = 1 << 4;
	private const uint CounterClockwise = 0x901;
	private const uint FaceFront = 0x404;
	private const uint FaceBoth = 0x408;
	private const uint PolygonLine = 0x1B01;
	private const int StencilFailWord = 1;
	private const int BlendWords = 8;
	private const int Always = 7;

	public static int CountTargets( Engine3D engine ) => Math.Min( (int)(engine.Registers[TargetControl] & 15), TargetCount );

	public static int MapTarget( Engine3D engine, int index ) => (int)(engine.Registers[TargetControl] >> 4 + index * 3 & 7);

	public static uint GetColorFormat( Engine3D engine, int index ) => engine.Registers[ColorTarget + index * ColorTargetStep + 4];

	private static SampleGrid GetSamples( Engine3D engine ) => SampleGrid.FromMode( engine.Registers[MultisampleMode] );

	public static bool TryGetColor( Engine3D engine, int index, int layer, out SurfaceBinding binding )
	{
		uint[] registers = engine.Registers;
		int at = ColorTarget + index * ColorTargetStep;
		uint format = registers[at + 4];
		binding = default;
		if ( format == 0 || registers[at + 2] == 0 )
			return false;

		if ( !SurfaceFormat.TryGetColor( format, out SurfaceFormat kind ) )
			return false;

		uint layout = registers[at + 5];
		int height = (int)registers[at + 3];
		bool isLinear = (layout & LinearLayout) != 0;
		int width = isLinear ? (int)registers[at + 2] / kind.TexelSize : (int)registers[at + 2];
		BlockLayout blocks = isLinear
			? new BlockLayout( (int)registers[at + 2], height )
			: new BlockLayout( width * kind.TexelSize, height, (int)(layout >> 4 & 7), (int)(layout >> 8 & 7) );
		ulong address = (ulong)registers[at] << 32 | registers[at + 1];
		layer += (int)registers[at + 8];
		address += (layout & VolumeLayout) != 0 ? (ulong)blocks.GetOffset( 0, 0, layer ) : (ulong)layer * registers[at + 7] << LayerSizeShift;
		binding = new SurfaceBinding( address, width, height, GetSamples( engine ), kind, (ulong)blocks.SliceExtent,
			format is 0xC3 or 0xC6 or 0xC7 or 0xCE or 0xD7 or 0xE6 or 0xE7 or 0xF8 or 0xF9 or 0xFA );
		return true;
	}

	public static bool TryGetDepth( Engine3D engine, int layer, out SurfaceBinding binding )
	{
		uint[] registers = engine.Registers;
		binding = default;
		if ( registers[DepthTargetEnable] == 0 || !SurfaceFormat.TryGetDepth( registers[DepthTarget + 2], out SurfaceFormat kind ) )
			return false;

		uint layout = registers[DepthTarget + 3];
		int width = (int)registers[DepthTargetSize];
		int height = (int)registers[DepthTargetSize + 1];
		BlockLayout blocks = new( width * kind.TexelSize, height, (int)(layout >> 4 & 7), (int)(layout >> 8 & 7) );
		ulong address = (ulong)registers[DepthTarget] << 32 | registers[DepthTarget + 1];
		address += (ulong)layer * registers[DepthTarget + 4] << LayerSizeShift;
		binding = new SurfaceBinding( address, width, height, GetSamples( engine ), kind, (ulong)blocks.SliceExtent, false );
		return width > 0 && height > 0;
	}

	public static int CountLayers( Engine3D engine )
	{
		uint[] registers = engine.Registers;
		int at = ColorTarget + MapTarget( engine, 0 ) * ColorTargetStep;
		bool hasColor = CountTargets( engine ) > 0 && registers[at + 4] != 0;
		return Math.Max( (int)((hasColor ? registers[at + 6] : registers[DepthTargetSize + 2]) & 0xFFFF), 1 );
	}

	public static PixelRectangle GetScreen( Engine3D engine )
	{
		uint x = engine.Registers[ScreenScissor];
		uint y = engine.Registers[ScreenScissor + 1];
		int left = (int)(x & 0xFFFF);
		int top = (int)(y & 0xFFFF);
		return new PixelRectangle( left, top, left + (int)(x >> 16), top + (int)(y >> 16) );
	}

	public static PixelRectangle GetScissor( Engine3D engine, in PixelRectangle limit )
	{
		uint[] registers = engine.Registers;
		if ( registers[Scissor] == 0 )
			return limit;

		uint x = registers[Scissor + 1];
		uint y = registers[Scissor + 2];
		int top = (int)(y & 0xFFFF);
		int bottom = (int)(y >> 16);
		if ( IsNegated( engine ) )
		{
			int height = (int)(registers[ScreenScissor + 1] >> 16);
			(top, bottom) = (height - bottom, height - top);
		}

		return limit.Intersect( new PixelRectangle( (int)(x & 0xFFFF), top, (int)(x >> 16), bottom ) );
	}

	public static bool IsNegated( Engine3D engine ) => (engine.Registers[VerticalControl] & NegateVertical) != 0;

	public static PixelRectangle GetViewport( Engine3D engine )
	{
		uint x = engine.Registers[ViewportExtents];
		uint y = engine.Registers[ViewportExtents + 1];
		int left = (int)(x & 0xFFFF);
		int top = (int)(y & 0xFFFF);
		return new PixelRectangle( left, top, left + (int)(x >> 16), top + (int)(y >> 16) );
	}

	public static void ReadVertices( Engine3D engine, PipelineState state )
	{
		uint[] registers = engine.Registers;
		uint used = 0;
		for ( int i = 0; i < PipelineState.AttributeCount; i++ )
		{
			bool isRead = state.Vertex.Inputs[i] != 0;
			state.Attributes[i] = isRead ? registers[VertexAttributes + i] : 0;
			if ( !isRead || !VertexFormat.TryDecode( state.Attributes[i], out VertexFormat format ) )
				continue;

			if ( (registers[VertexBuffers + format.Buffer * 4] & EnabledBuffer) != 0 )
				used |= 1u << format.Buffer;
			else
				state.Attributes[i] = VertexFormat.Disabled;
		}

		for ( int i = 0; i < PipelineState.BufferCount; i++ )
		{
			bool isUsed = (used >> i & 1) != 0;
			state.Strides[i] = isUsed ? registers[VertexBuffers + i * 4] & 0xFFF : 0;
			state.Divisors[i] = isUsed && registers[InstancedFlags + i] != 0 ? Math.Max( registers[VertexBuffers + i * 4 + 3], 1 ) : 0;
		}
	}

	public static (ulong Address, uint Size) GetFeedbackBuffer( Engine3D engine, int index )
	{
		int first = FeedbackBuffers + index * 8;
		return ((ulong)engine.Registers[first] << 32 | engine.Registers[first + 1], engine.Registers[first + 2]);
	}

	public static ulong GetVertexBuffer( Engine3D engine, int index )
		=> (ulong)engine.Registers[VertexBuffers + index * 4 + 1] << 32 | engine.Registers[VertexBuffers + index * 4 + 2];

	public static ulong GetVertexBufferSize( Engine3D engine, int index )
	{
		ulong end = (ulong)engine.Registers[VertexBufferEnds + index * 2] << 32 | engine.Registers[VertexBufferEnds + index * 2 + 1];
		return end - GetVertexBuffer( engine, index ) + 1;
	}

	public static void ReadDepth( Engine3D engine, PipelineState state, bool hasDepth, bool hasStencil )
	{
		uint[] registers = engine.Registers;
		bool isTested = hasDepth && registers[DepthTestEnable] != 0;
		uint function = isTested ? (uint)GetComparison( registers[DepthFunction] ) : Always;
		state.Depth = isTested ? 1u | (registers[DepthWriteEnable] != 0 ? 2u : 0) | function << 4 : function << 4;
		state.IsDepthClamped = (registers[ViewVolumeClip] & ClampDisabled) == 0;

		bool isBiased = hasDepth && registers[FillBiasEnable] != 0;
		state.DepthBias = isBiased ? (int)(ToFloat( registers[DepthBiasUnits] ) / 2f) : 0;
		state.SlopeBias = isBiased ? ToFloat( registers[DepthBiasFactor] ) : 0f;
		state.BiasLimit = isBiased ? ToFloat( registers[DepthBiasClamp] ) : 0f;

		if ( !hasStencil || registers[StencilTest] == 0 )
		{
			state.Stencil = 0;
			state.StencilFront = 0;
			state.StencilBack = 0;
			return;
		}

		uint reference = registers[StencilTest + 5] & 0xFF;
		uint readMask = registers[StencilTest + 6] & 0xFF;
		uint writeMask = registers[StencilTest + 7] & 0xFF;
		state.Stencil = 1u | reference << 8 | readMask << 16 | writeMask << 24;
		uint front = ReadStencilFace( registers.AsSpan( StencilTest + StencilFailWord ) );
		uint back = registers[StencilBack] != 0 && !state.IsPoint ? ReadStencilFace( registers.AsSpan( StencilBack + StencilFailWord ) ) : front;
		(state.StencilFront, state.StencilBack) = IsFaceFlipped( engine, state.IsPoint ) ? (back, front) : (front, back);
	}

	public static bool HasSeparateStencilMasks( Engine3D engine )
	{
		uint[] registers = engine.Registers;
		return registers[StencilTest] != 0 && registers[StencilBack] != 0
			&& (registers[StencilBackMasks] != registers[StencilTest + 5]
				|| registers[StencilBackMasks + 1] != registers[StencilTest + 7]
				|| registers[StencilBackMasks + 2] != registers[StencilTest + 6]);
	}

	private static uint ReadStencilFace( ReadOnlySpan<uint> words )
		=> GetStencilOperation( words[0] ) | GetStencilOperation( words[1] ) << 4 | GetStencilOperation( words[2] ) << 8 | (uint)GetComparison( words[3] ) << 12;

	public static void ReadCoverage( Engine3D engine, PipelineState state, RenderSurface target )
		=> state.HasAlphaCoverage = target.Samples.Count > 1 && (engine.Registers[MultisampleControl] & AlphaToCoverage) != 0;

	public static bool HasAlphaToOne( Engine3D engine ) => (engine.Registers[MultisampleControl] & AlphaToOne) != 0;

	public static float GetPointSize( Engine3D engine ) => ToFloat( engine.Registers[PointSize] );

	public static bool ReadRaster( Engine3D engine, PipelineState state, bool isPoint )
	{
		uint[] registers = engine.Registers;
		state.IsPoint = isPoint;
		state.HasProgramPointSize = isPoint && registers[ProgramPointSizeEnable] != 0 && state.Vertex.WritesPointSize;
		state.IsPointFlipped = isPoint && (registers[PointCoordinateControl] & PointOriginTop) == 0;
		state.IsWireframe = !isPoint && registers[PolygonModeFront] == PolygonLine;
		state.ClipDistances = (int)(registers[ClipDistanceEnable] & 0xFF & state.LastBeforePixel.ClipDistances);
		state.Cull = CullMode.None;
		if ( isPoint || registers[CullEnable] == 0 )
			return true;

		uint face = registers[CullEnable + 2];
		if ( face == FaceBoth )
			return false;
		state.Cull = face == FaceFront != IsFaceFlipped( engine, isPoint ) ? CullMode.Front : CullMode.Back;
		return true;
	}

	public static bool IsFaceFlipped( Engine3D engine, bool isPoint )
	{
		bool isCounterClockwise = engine.Registers[CullEnable + 1] == CounterClockwise;
		bool isFlipped = (engine.Registers[VerticalControl] & FlipFaces) == 0;
		return !isPoint && isCounterClockwise != isFlipped;
	}

	public static int GetAlphaTest( Engine3D engine )
	{
		int comparison = GetComparison( engine.Registers[AlphaFunction] );
		return engine.Registers[AlphaTestEnable] != 0 && comparison != Always ? comparison + 1 : 0;
	}

	public static void ReadTarget( Engine3D engine, PipelineState state, in SurfaceBinding binding, int target )
	{
		uint[] registers = engine.Registers;
		uint mask = registers[ColorMasks + (registers[ColorMaskShared] != 0 ? 0 : target)];
		state.ColorMask = mask & 1 | mask >> 3 & 2 | mask >> 6 & 4 | mask >> 9 & 8;

		bool isIndependent = registers[BlendIndependent] != 0;
		if ( binding.Kind.IsInteger || registers[BlendEnable + (isIndependent ? target : 0)] == 0 )
		{
			state.Blend = 0;
			return;
		}

		int at = isIndependent ? IndependentBlend + target * BlendWords : CommonBlend;
		int alphaTarget = at + (isIndependent ? 6 : 7);
		bool isSeparate = registers[at] != 0;
		uint blend = 1u
			| GetFactor( registers[at + 2], binding.HasNoAlpha ) << 4
			| GetFactor( registers[at + 3], binding.HasNoAlpha ) << 8
			| GetBlendOperation( registers[at + 1] ) << 12;
		state.Blend = isSeparate
			? blend | GetFactor( registers[at + 5], binding.HasNoAlpha ) << 16 | GetFactor( registers[alphaTarget], binding.HasNoAlpha ) << 20 | GetBlendOperation( registers[at + 4] ) << 24
			: blend | (blend & 0x7FF0) << 12;
	}

	public static int GetComparison( uint value ) => (int)(value >= 0x200 ? value - 0x200 : value - 1) & 7;

	private static uint GetStencilOperation( uint value ) => value switch
	{
		2 or 0 => 1,
		3 or 0x1E01 => 2,
		4 or 0x1E02 => 3,
		5 or 0x1E03 => 4,
		6 or 0x150A => 5,
		7 or 0x8507 => 6,
		8 or 0x8508 => 7,
		_ => 0,
	};

	private static uint GetBlendOperation( uint value ) => value switch
	{
		2 or 0x800A => 1,
		3 or 0x800B => 2,
		4 or 0x8007 => 3,
		5 or 0x8008 => 4,
		_ => 0,
	};

	private static uint GetFactor( uint value, bool hasNoAlpha )
	{
		uint factor = value switch
		{
			0x4000 => 0u,
			0x4001 => 1u,
			>= 0x4300 and <= 0x4308 => value - 0x4300 + 2,
			0xC001 or 0xC002 or 0xC003 or 0xC004 => 11u,
			0xC900 => 12u,
			0xC901 => 13u,
			0xC902 => 14u,
			0xC903 => 15u,
			>= 1 and <= 11 => value - 1,
			_ => GetOtherFactor( value ),
		};
		return hasNoAlpha && factor == 6 ? 1 : hasNoAlpha && factor == 7 ? 0 : factor;
	}

	private static uint GetOtherFactor( uint value ) => value switch
	{
		0x10 => 12,
		0x11 => 13,
		0x12 => 14,
		0x13 => 15,
		_ => 11,
	};

	public static float ToFloat( uint bits ) => BitConverter.UInt32BitsToSingle( bits );
}
