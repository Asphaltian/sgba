namespace Emulotl.Switch;

public readonly record struct TextureDescriptor( uint Word0, uint Word1, uint Word2, uint Word3, uint Word4, uint Word5, uint Word7 )
{
	public const int Words = 8;

	private const uint Green24Red8 = 0x0E;
	private const uint Red32 = 0x0F;
	private const uint Depth24Stencil8 = 0x29;
	private const uint SignedInteger = 3;
	private const uint UnsignedInteger = 4;
	private const uint Float = 7;
	private const int TargetLine = 0;
	private const int TargetVolume = 2;
	private const int TargetCube = 3;
	private const int TargetLineArray = 4;
	private const int TargetPlaneArray = 5;
	private const int TargetCubeArray = 8;

	public static TextureDescriptor Read( ReadOnlySpan<uint> words ) => new( words[0], words[1], words[2], words[3], words[4], words[5], words[7] );

	public static bool TryCreate( in BlitSurface surface, in SurfaceFormat kind, ulong address, out TextureDescriptor descriptor )
	{
		const uint Forward = 0xB1A;
		const uint Reversed = 0xA9C;
		const uint PitchKind = 2 << 21;
		const uint BlockKind = 3 << 21;
		const uint Encoded = 1 << 22;
		const uint PlaneTarget = 1 << 23;
		const uint Normalized = 1u << 31;

		uint format = TextureFormat.FromSurface( surface.Format );
		descriptor = new TextureDescriptor(
			format | (kind.IsReversed ? Reversed : Forward) << 19,
			(uint)address,
			(uint)(address >> 32) | (surface.IsLinear ? PitchKind : BlockKind),
			surface.IsLinear ? (uint)surface.Pitch >> 5 : (uint)(surface.BlockHeightBits << 3 | surface.BlockDepthBits << 6),
			(uint)(surface.Width - 1) | (kind.IsLinearized ? Encoded : 0) | PlaneTarget,
			(uint)(surface.Height - 1) | Normalized,
			0 );
		return format != 0;
	}

	public uint Format => Word0 & 0x7FFFF;
	public bool IsWord => (Format & 0x7F) == Red32;
	public uint Order => Word0 >> 19 & 0xFFF;
	public bool HasDepthInGreen => (Format & 0x7F) is Depth24Stencil8 or Green24Red8;
	public bool IsFloat => (Format >> 7 & 7) == Float;
	public bool IsInteger => (Format >> 7 & 7) is SignedInteger or UnsignedInteger && !HasDepthInGreen;
	public ulong Address => Word1 | (ulong)(Word2 & 0xFFFF) << 32;
	public int Kind => (int)(Word2 >> 21 & 7);
	public bool IsBlockLinear => Kind is 3 or 4;
	public int Pitch => (int)(Word3 & 0xFFFF) << 5;
	public int BlockHeightBits => (int)(Word3 >> 3 & 7);
	public int BlockDepthBits => (int)(Word3 >> 6 & 7);
	public int TileWidthBits => (int)(Word3 >> 10 & 7);
	public int Levels => IsBlockLinear ? (int)(Word3 >> 28) + 1 : 1;
	public int Width => ((int)(Word4 & 0xFFFF) + 1) * Samples.X;
	public bool IsEncoded => (Word4 & 1 << 22) != 0;
	public int Target => (int)(Word4 >> 23 & 15);
	public int Height => Target is TargetLine or TargetLineArray ? 1 : ((int)(Word5 & 0xFFFF) + 1) * Samples.Y;
	public bool IsNormalized => (Word5 & 1u << 31) != 0;
	public int BaseLevel => (int)(Word7 & 15);
	public int LastLevel => (int)(Word7 >> 4 & 15);
	public SampleGrid Samples => SampleGrid.FromMode( Word7 >> 8 & 15 );

	public TextureDescriptor Limit( in SamplerDescriptor sampler )
	{
		int last = Math.Min( LastLevel, Levels - 1 );
		int first = Math.Min( BaseLevel + sampler.FirstLevel, last );
		int limit = Math.Clamp( BaseLevel + sampler.LastLevel, first, last );
		return first <= BaseLevel && limit == last ? this : this with { Word7 = Word7 & ~0xFFu | (uint)(first | limit << 4) };
	}

	public int Depth => Target == TargetVolume ? (int)(Word5 >> 16 & 0x3FFF) + 1 : 1;

	public int Layers => Target switch
	{
		TargetLineArray or TargetPlaneArray => (int)(Word5 >> 16 & 0x3FFF) + 1,
		TargetCube => 6,
		TargetCubeArray => ((int)(Word5 >> 16 & 0x3FFF) + 1) * 6,
		_ => 1,
	};
}
