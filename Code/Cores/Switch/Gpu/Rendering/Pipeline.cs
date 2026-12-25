namespace Emulotl.Switch;

public readonly record struct PipelineTarget( ImageFormat Color, ImageFormat Depth, bool AreLines, int Samples );

public readonly record struct PipelineVariant( Pipeline Pipeline, PipelineTarget Target );

public sealed class Pipeline( ShaderProgram program, RenderSettings settings )
{
	private readonly List<PipelineTarget> _targets = new();
	private Material _material;
	private volatile bool _isProven;

	public ShaderProgram Program => program;
	public RenderSettings Settings => settings;
	public PipelineState State { get; init; }
	public FillState? Fill { get; init; }
	public IReadOnlyList<PipelineTarget> Targets => _targets;
	public bool IsProven { get => _isProven; set => _isProven = value; }
	public bool IsStored => State is not null || Fill is not null;
	public bool IsScreenLoop => settings.Depth == 0 && program.HasLoop;

	public bool AddTarget( PipelineTarget target )
	{
		if ( _targets.Contains( target ) )
			return false;

		_targets.Add( target );
		return true;
	}

	public Material GetMaterial() => _material ??= program.File is null ? null : program.CreateMaterial( settings );
}
