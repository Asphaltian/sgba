namespace Emulotl.Switch;

public sealed class ShaderProgram
{
	private const ulong HashStart = 0xCBF29CE484222325;
	private const ulong HashPrime = 0x100000001B3;

	private const string LoopStart = "for ( ;; )";

	private int _vertex;
	private Dictionary<RenderSettings, int> _pixels;

	public string Vertex { get; private set; }
	public string Pixel { get; private set; }
	public string Compute { get; private set; }
	public ulong Hash { get; }
	public bool IsCompute { get; }
	public bool HasDiscard { get; }
	public bool HasLoop { get; }
	public bool IsAwaited { get; set; }
	public bool IsInterpreter { get; init; }
	public bool IsAlone => IsCompute || IsInterpreter;
	public TranslatedShader Source { get; init; }
	public Vector3Int Size { get; init; }
	public List<Pipeline> Pipelines { get; } = new();
	public RenderSettings[] States { get; private set; }
	public ShaderFile File { get; private set; }
	public ComputeShader Shader { get; private set; }
	public bool IsReady { get; private set; }

	public ShaderProgram( string vertex, string pixel )
	{
		Vertex = vertex;
		Pixel = pixel;
		HasDiscard = pixel.Contains( "discard" );
		HasLoop = vertex.Contains( LoopStart ) || pixel.Contains( LoopStart );
		Hash = GetHash( vertex, pixel );
	}

	public ShaderProgram( string compute )
	{
		Compute = compute;
		IsCompute = true;
		Hash = GetHash( compute );
	}

	public static ulong GetHash( params ReadOnlySpan<string> texts )
	{
		ulong hash = HashStart;
		foreach ( string text in texts )
		{
			foreach ( char letter in text )
				hash = (hash ^ letter) * HashPrime;
			hash = (hash ^ char.MaxValue) * HashPrime;
		}

		return hash;
	}

	public void Close() => States ??= Pipelines.SelectMany( pipeline => pipeline.Settings.GetFamily() ).Distinct().ToArray();

	public bool Covers( RenderSettings settings ) => States is null || States.Contains( settings );

	public void Finish( ShaderFile file, int vertex = 0, Dictionary<RenderSettings, int> pixels = null )
	{
		File = file;
		_vertex = vertex;
		_pixels = pixels;
		if ( IsCompute && file is not null )
			Shader = new ComputeShader( file.Shader );
		Vertex = Pixel = Compute = null;
		IsReady = true;
	}

	public Material CreateMaterial( RenderSettings settings )
	{
		Material material = Material.FromShader( File.Shader ).CreateCopy();
		material.SetFeature( "F_VERTEX", _vertex );
		material.SetFeature( "F_PIXEL", _pixels[settings] );
		return material;
	}
}
