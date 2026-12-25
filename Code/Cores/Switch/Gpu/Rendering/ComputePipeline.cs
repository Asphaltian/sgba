namespace Emulotl.Switch;

public sealed class ComputePipeline( Pipeline pipeline, StageLayout layout )
{
	private InterpretedProgram _interpreted;
	private bool _isAssembled;

	public Pipeline Pipeline => pipeline;
	public StageLayout Layout => layout;

	public InterpretedProgram GetInterpreted()
	{
		if ( _isAssembled )
			return _interpreted;

		_isAssembled = true;
		return _interpreted = InterpretedProgram.Assemble( pipeline.Program );
	}
}
