namespace Emulotl.Switch;

public enum ShaderStage : byte
{
	Vertex,
	TessellationControl,
	TessellationEvaluation,
	Geometry,
	Fragment,
	Compute,
}

public enum Interpolation : byte
{
	Unused,
	Constant,
	Perspective,
	ScreenLinear,
}

public readonly struct ShaderHeader
{
	public const int Size = 0x50;

	private readonly uint[] _words;

	public ShaderHeader( uint[] words ) => _words = words;

	public ShaderHeader( int localMemorySize )
	{
		_words = new uint[Size / 4];
		_words[1] = (uint)localMemorySize;
	}

	public int LocalMemorySize => (int)(_words[1] & 0xFFFFFF);

	public int Invocations => (int)(_words[2] >> 24);

	public int OutputTopology => (int)(_words[3] >> 24 & 0xF);

	public int OutputVertices => (int)(_words[4] & 0xFFF);

	public uint TargetMask => _words[18];

	public bool WritesDepth => (_words[19] & 2) != 0;

	public Interpolation GetInterpolation( int attribute )
	{
		uint map = _words[6 + attribute / 4] >> attribute % 4 * 8;
		for ( int component = 0; component < 4; component++ )
		{
			Interpolation kind = (Interpolation)(map >> component * 2 & 3);
			if ( kind != Interpolation.Unused )
				return kind;
		}

		return Interpolation.Unused;
	}
}
