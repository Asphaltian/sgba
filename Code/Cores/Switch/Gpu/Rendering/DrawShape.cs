using System.Threading.Tasks;

namespace Emulotl.Switch;

public sealed class DrawShape( PipelineState state )
{
	private Task<InterpretedProgram> _assembly;

	public RecordLayout Layout { get; } = new( state );
	public ulong Program { get; set; }
	public InterpretedProgram Interpreted => _assembly.Result;
	public bool IsRefused => _assembly is { IsCompleted: true, Result: null };

	public ShaderProgram Build() => ShaderSource.Build( state, Layout );

	public void Assemble() => _assembly ??= GameTask.RunInThreadAsync( () => InterpretedProgram.Assemble( Build(), state ) );
}
