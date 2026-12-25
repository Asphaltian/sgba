namespace Emulotl.Switch;

public sealed class InterpretedProgram
{
	private readonly uint[] _vertex;
	private readonly uint[] _pixel;
	private long _planNumber;
	private int _place;

	private InterpretedProgram( uint[] vertex, uint[] pixel )
	{
		_vertex = vertex;
		_pixel = pixel;
	}

	public static InterpretedProgram Assemble( ShaderProgram program, PipelineState state )
	{
		try
		{
			return new InterpretedProgram( InterpreterAssembler.AssembleVertex( program.Vertex, state ), InterpreterAssembler.AssemblePixel( program.Pixel, state ) );
		}
		catch ( NotSupportedException ex )
		{
			EmuLog.Write( LogCategory.Video, LogLevel.Stub, $"Program can't be interpreted: {ex.Message}" );
			return null;
		}
	}

	public void WritePlaces( FramePlan plan, Span<uint> header )
	{
		if ( _planNumber != plan.Number )
		{
			_planNumber = plan.Number;
			_place = plan.Reserve( _vertex.Length + _pixel.Length );
			_vertex.CopyTo( plan.Words, _place );
			_pixel.CopyTo( plan.Words, _place + _vertex.Length );
		}

		header[RecordLayout.VertexCode] = (uint)(plan.Start + _place);
		header[RecordLayout.PixelCode] = (uint)(plan.Start + _place + _vertex.Length);
	}
}
