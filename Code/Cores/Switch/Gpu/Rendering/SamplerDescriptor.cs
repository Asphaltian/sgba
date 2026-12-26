using Sandbox.Rendering;

namespace Emulotl.Switch;

public readonly record struct SamplerDescriptor( uint Address, uint Filter, uint Levels, uint BorderRed, uint BorderGreen, uint BorderBlue, uint BorderAlpha )
{
	public const int Words = 8;

	private const uint BorderMode = 3;
	private const uint FirstMirroredOnce = 5;
	private const uint MirroredBorderMode = 6;
	private const int MirrorShift = 3;
	private const int CompareEnable = 1 << 9;
	private const float NoLevels = -15f;
	private const int LevelFraction = 8;
	private const int LevelHalf = 1 << LevelFraction - 1;
	private const int MaxLevel = 15;

	private static readonly int[] _anisotropies = { 1, 2, 4, 6, 8, 10, 12, 16 };

	public static SamplerDescriptor Read( ReadOnlySpan<uint> words ) => new( words[0], words[1], words[2], words[4], words[5], words[6], words[7] );

	public int Comparison => (Address & CompareEnable) != 0 ? (int)(Address >> 10 & 7) : 7;
	public int FirstLevel => HasLevels ? (int)(Levels & 0xFFF) >> LevelFraction : 0;
	public int LastLevel => HasLevels ? (int)(Levels >> 12 & 0xFFF) + LevelHalf >> LevelFraction : MaxLevel;
	private bool HasBorder => (BorderRed | BorderGreen | BorderBlue | BorderAlpha) != 0;
	public Color Border => new( ToFloat( BorderRed ), ToFloat( BorderGreen ), ToFloat( BorderBlue ), ToFloat( BorderAlpha ) );
	public bool IsLinear => (Filter & 3) == 2;
	public SamplerDescriptor Nearest => this with { Filter = Filter & ~0x33u | 0x11 };

	private int Anisotropy => _anisotropies[Address >> 20 & 7];
	private bool HasLevels => LevelFilter >= 2;
	private int LevelFilter => (int)(Filter >> 6 & 3);
	private float LevelBias => ((int)(Filter << 7) >> 19) / 256f;

	public SamplerState Create() => new()
	{
		Filter = GetFilter(),
		AddressModeU = GetAddress( Address & 7 ),
		AddressModeV = GetAddress( Address >> 3 & 7 ),
		AddressModeW = GetAddress( Address >> 6 & 7 ),
		MipLodBias = HasLevels ? LevelBias : NoLevels,
		MaxAnisotropy = Anisotropy,
	};

	public uint GetAxes( int count )
	{
		uint axes = 0;
		for ( int i = 0; i < count; i++ )
		{
			uint mode = Address >> i * 3 & 7;
			if ( HasBorder && mode is BorderMode or MirroredBorderMode )
				axes |= 1u << i;
			if ( mode >= FirstMirroredOnce )
				axes |= 1u << i + MirrorShift;
		}

		return axes;
	}

	private FilterMode GetFilter()
	{
		if ( !IsLinear && (Filter >> 4 & 3) != 2 )
			return FilterMode.Point;
		if ( LevelFilter < 3 )
			return FilterMode.Bilinear;
		return Anisotropy > 1 ? FilterMode.Anisotropic : FilterMode.Trilinear;
	}

	private static TextureAddressMode GetAddress( uint mode ) => mode switch
	{
		0 => TextureAddressMode.Wrap,
		1 => TextureAddressMode.Mirror,
		BorderMode or MirroredBorderMode => TextureAddressMode.Border,
		_ => TextureAddressMode.Clamp,
	};

	private static float ToFloat( uint bits ) => BitConverter.UInt32BitsToSingle( bits );
}
