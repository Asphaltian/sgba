namespace Emulotl.Switch;

public sealed class ShaderFile( Shader shader )
{
	private readonly Material _probe = Material.FromShader( shader ).CreateCopy();

	public Shader Shader { get; } = shader;
	public int LastPlay { get; set; }
	public int LastWarming { get; set; }
	public int LastUse => Math.Max( LastPlay, LastWarming );
	public int Refresh { get; set; }

	public Material GetProbe()
	{
		_probe.Shader = Shader;
		return _probe;
	}
}
