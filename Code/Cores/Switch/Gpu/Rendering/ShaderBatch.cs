using System.Threading.Tasks;

namespace Emulotl.Switch;

public sealed class ShaderBatch
{
	public const int Limit = 8;

	private const string FileName = "batch.shader";

	private readonly ProgramBatch _batch;
	private readonly ShaderFiles _files;
	private readonly StageList _stages;
	private readonly Task<Shader> _compilation;

	public ShaderBatch( ProgramBatch batch, ShaderFiles files )
	{
		_batch = batch;
		_files = files;
		_stages = batch.Programs[0].IsCompute ? null : new StageList( batch.Programs );
		_compilation = Compile( batch.Programs[0].Compute );
	}

	public PipelineVariant[] Variants => _batch.Variants;
	public bool IsFinished => _compilation.IsCompleted;
	public bool IsCompiled => _compilation.IsCompletedSuccessfully && _compilation.Result is { IsValid: true };

	public void Finish( List<ShaderBatch> retries )
	{
		ShaderProgram[] programs = _batch.Programs;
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

	private async Task<Shader> Compile( string compute )
	{
		(BaseFileSystem files, string path) = await GameTask.RunInThreadAsync( () => WriteFile( compute ) );
		return await Shader.CompileFileAsync( files, path );
	}

	private (BaseFileSystem Files, string Path) WriteFile( string compute )
	{
		string text = compute is null ? _stages.Write() : ShaderLibrary.ComputeHeader + ShaderLibrary.Complete( compute );
		string folder = $"switch_{ShaderProgram.GetHash( text ):x16}";
		BaseFileSystem files = FileSystem.CreateMemoryFileSystem();
		files.CreateDirectory( folder );
		files.WriteAllText( $"{folder}/{FileName}", text );
		return (files, $"{folder}/{FileName}");
	}
}
