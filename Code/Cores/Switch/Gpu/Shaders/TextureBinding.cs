namespace Emulotl.Switch;

public enum TextureShape : byte
{
	Line,
	LineArray,
	Plane,
	PlaneArray,
	Volume,
	VolumeArray,
	Cube,
	CubeArray,
}

public readonly record struct UniformSource( int Slot, int Offset )
{
	public static readonly UniformSource None = new( -1, 0 );
}

public readonly record struct TextureBinding( UniformSource Texture, UniformSource Sampler, TextureShape Shape );
