namespace Emulotl.Switch;

public sealed class InterpretedProgram
{
	private readonly uint[] _code;
	private readonly int _pixel;
	private long _planNumber;
	private int _place;

	public int Size => _code.Length;

	private InterpretedProgram( uint[] first, uint[] second )
	{
		_code = [.. first, .. second];
		_pixel = first.Length;
	}

	public static InterpretedProgram Assemble( ShaderProgram program, PipelineState state = null )
	{
		try
		{
			return program.IsCompute
				? new InterpretedProgram( InterpreterAssembler.AssembleCompute( program.Compute ), [] )
				: new InterpretedProgram( InterpreterAssembler.AssembleVertex( program.Vertex, state ), InterpreterAssembler.AssemblePixel( program.Pixel, state ) );
		}
		catch ( NotSupportedException ex )
		{
			EmuLog.Write( LogCategory.Video, LogLevel.Stub, $"Program can't be interpreted: {ex.Message}" );
			return null;
		}
	}

	public int Write( FramePlan plan )
	{
		if ( _planNumber != plan.Number )
		{
			_planNumber = plan.Number;
			int at = plan.Reserve( _code.Length );
			_code.CopyTo( plan.Words, at );
			_place = plan.Start + at;
		}

		return _place;
	}

	public void WritePlaces( FramePlan plan, Span<uint> header )
	{
		int place = Write( plan );
		header[RecordLayout.VertexCode] = (uint)place;
		header[RecordLayout.PixelCode] = (uint)(place + _pixel);
	}
}
