namespace Emulotl.Switch;

public sealed class TranslatedShader
{
	public const int UniformSlots = 18;
	public const int UniformLimit = 0x4000;
	public const int UserAttributes = 32;

	public int Id { get; set; }
	public ShaderStage Stage { get; init; }
	public byte[] Code { get; set; }
	public uint[] Jumps { get; set; } = [];
	public ComputeMemory Memory { get; set; }
	public string Declarations { get; set; }
	public string Body { get; set; }
	public int[] UniformSizes { get; } = new int[UniformSlots];
	public byte[] Inputs { get; } = new byte[UserAttributes];
	public byte[] Outputs { get; } = new byte[UserAttributes];
	public Interpolation[] Interpolations { get; } = new Interpolation[UserAttributes];
	public List<TextureBinding> Textures { get; } = new();
	public HashSet<int> FixedLevels { get; } = new();
	public TextureBinding? Image { get; set; }
	public List<int> Storages { get; } = new();
	public HashSet<int> WrittenStorages { get; } = new();
	public bool WritesMemory => WrittenStorages.Count > 0;
	public bool UsesSharedMemory { get; set; }
	public int StripTriangles { get; set; }
	public byte ClipDistances { get; set; }
	public bool WritesPointSize { get; set; }
	public bool WritesPosition { get; set; }
	public bool WritesLayer { get; set; }
	public bool ReadsLayer { get; set; }
	public bool ReadsPosition { get; set; }
	public bool ReadsPointCoordinate { get; set; }
	public bool ReadsFacing { get; set; }
	public bool ReadsInstance { get; set; }
	public bool WritesDepth { get; set; }
	public HashSet<string> Missing { get; } = new();
}
