namespace Emulotl.Switch;

public sealed class DrawShape( PipelineState state )
{
	private InterpretedProgram _interpreted;
	private bool _isAssembled;

	public RecordLayout Layout { get; } = new( state );
	public ulong Program { get; set; }

	public ShaderProgram Build() => ShaderSource.Build( state, Layout );

	public InterpretedProgram GetInterpreted()
	{
		if ( _isAssembled )
			return _interpreted;

		_isAssembled = true;
		return _interpreted = InterpretedProgram.Assemble( Build(), state );
	}
}
