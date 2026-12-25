namespace Emulotl.Switch;

public readonly record struct PipelineTarget( ImageFormat Color, ImageFormat Depth, bool AreLines, int Samples );

public sealed class Pipeline
{
	private readonly List<PipelineTarget> _targets = new();

	public ShaderProgram Program { get; private set; }
	public ulong Hash { get; }
	public bool IsCompute { get; }
	public bool HasDiscard { get; }
	public PipelineState State { get; }
	public FillState? Fill { get; }
	public TranslatedShader Shader { get; }
	public Vector3Int Size { get; }
	public PipelineTarget[] StoredTargets { get; private set; } = [];
	public ShaderFile File { get; private set; }
	public Material Material { get; private set; }
	public ComputeShader Compute { get; private set; }
	public bool IsReady { get; private set; }
	public int FirstUse { get; set; } = int.MaxValue;
	public bool IsStored => State is not null || Fill is not null || Shader is not null;

	public Pipeline( ShaderProgram program, PipelineState state )
	{
		Program = program;
		Hash = program.Hash;
		IsCompute = program.Compute is not null;
		HasDiscard = program.Pixel is not null && program.Pixel.Contains( "discard" );
		State = state;
	}

	public Pipeline( ShaderProgram program, FillState fill ) : this( program, null )
	{
		Fill = fill;
	}

	public Pipeline( ShaderProgram program, TranslatedShader shader, Vector3Int size ) : this( program, null )
	{
		Shader = shader;
		Size = size;
	}

	public bool AddTarget( PipelineTarget target )
	{
		if ( _targets.Contains( target ) )
			return false;

		_targets.Add( target );
		return true;
	}

	public void KeepTargets() => StoredTargets = [.. _targets];

	public void Finish( ShaderFile file, Material material, ComputeShader compute )
	{
		File = file;
		Material = material;
		Compute = compute;
		Program = null;
		IsReady = true;
	}
}
