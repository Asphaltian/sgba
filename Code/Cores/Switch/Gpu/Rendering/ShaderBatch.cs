using System.Threading.Tasks;

namespace Emulotl.Switch;

public sealed class ShaderBatch
{
	public const int Limit = 2;
	public const int MergeLimit = 32;

	public const string Folder = "switch";

	private readonly ProgramBatch _batch;
	private readonly ShaderFiles _files;
	private readonly InterpreterFile _interpreter;
	private readonly Task<Shader> _compilation;
	private StageList _stages;

	public ShaderBatch( ProgramBatch batch, ShaderFiles files )
	{
		_batch = batch;
		_files = files;
		if ( batch.Programs[0] is { IsInterpreter: true, IsCompute: false } program )
			_interpreter = files.FindInterpreter( program );
		_compilation = _interpreter?.Compile( batch.Programs[0], batch.Programs[0].States ) ?? Compile();
	}

	public PipelineVariant[] Variants => _batch.Variants;
	public bool IsFinished => _compilation.IsCompleted;
	public bool IsCompiled => _compilation.IsCompletedSuccessfully && _compilation.Result is { IsValid: true };

	public void Finish( List<ShaderBatch> retries )
	{
		ShaderProgram[] programs = _batch.Programs;
		if ( IsCompiled && _interpreter is not null )
		{
			_interpreter.Finish( programs[0], _files );
			_files.PrepareInterpreters( programs[0] );
			return;
		}

		if ( IsCompiled )
		{
			ShaderFile file = new( _compilation.Result );
			_files.Add( file );
			foreach ( ShaderProgram program in programs )
			{
				if ( program.IsCompute )
					program.Finish( file );
				else
					program.Finish( file, _stages.Vertices[program.Vertex], _stages.Pixels[program.Pixel] );
			}

			return;
		}

		if ( programs.Length > 1 )
		{
			int half = programs.Length / 2;
			retries.Add( new ShaderBatch( _batch.Take( ..half ), _files ) );
			retries.Add( new ShaderBatch( _batch.Take( half.. ), _files ) );
			return;
		}

		programs[0].Finish( null );
		EmuLog.Write( LogCategory.Video, LogLevel.Error, $"Shader failed to compile: {_compilation.Exception?.InnerException?.Message}" );
	}

	private async Task<Shader> Compile()
	{
		(BaseFileSystem files, string path) = await GameTask.RunInThreadAsync( WriteFile );
		return await Shader.CompileFileAsync( files, path );
	}

	private (BaseFileSystem Files, string Path) WriteFile()
	{
		BaseFileSystem files = FileSystem.CreateMemoryFileSystem();
		files.CreateDirectory( Folder );
		string header = ShaderLibrary.ComputeHeader;
		string text;
		if ( _batch.Programs[0].Compute is { } compute )
		{
			text = ShaderLibrary.Complete( compute );
		}
		else
		{
			_stages = new StageList( _batch.Programs );
			header = _stages.Declare();
			text = _stages.Write();
		}

		string name = $"{ShaderProgram.GetHash( header, text ):x16}";
		files.WriteAllText( $"{Folder}/{name}.slangh", text );
		files.WriteAllText( $"{Folder}/{name}.shader", $"{header}#include \"{name}.slangh\"\n" );
		return (files, $"{Folder}/{name}.shader");
	}
}
