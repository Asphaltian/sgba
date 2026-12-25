using System.Diagnostics;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Emulotl.Switch;

public sealed class ShaderBatch
{
	public const int Limit = 32;

	private const string FileName = "batch.shader";

	private readonly Pipeline[] _pipelines;
	private readonly Dictionary<string, int> _vertices = new();
	private readonly Dictionary<string, int> _pixels = new();
	private readonly ShaderFiles _files;
	private readonly Task<ShaderFile> _compilation;
	private int _finished;

	public ShaderBatch( Pipeline[] pipelines, ShaderFiles files, CancellationToken token = default )
	{
		_files = files;
		_pipelines = pipelines;
		foreach ( Pipeline pipeline in pipelines.Where( pipeline => !pipeline.IsCompute ) )
		{
			_vertices.TryAdd( pipeline.Program.Vertex, _vertices.Count );
			_pixels.TryAdd( pipeline.Program.Pixel, _pixels.Count );
		}

		_compilation = Compile( token );
	}

	public ReadOnlySpan<Pipeline> Pipelines => _pipelines;
	public bool IsFinished => _compilation.IsCompleted;
	public bool IsCompiled => _compilation.IsCompletedSuccessfully && _compilation.Result is not null;

	public bool TryFinish( List<ShaderBatch> retries, long deadline )
	{
		if ( !IsFinished )
			return false;

		if ( IsCompiled )
		{
			ShaderFile file = _compilation.Result;
			while ( _finished < _pipelines.Length && Stopwatch.GetTimestamp() < deadline )
			{
				Pipeline pipeline = _pipelines[_finished++];
				if ( pipeline.IsCompute )
					pipeline.Finish( file, null, new ComputeShader( file.Shader ) );
				else
					pipeline.Finish( file, CreateMaterial( file.Shader, pipeline.Program ), null );
			}

			return _finished == _pipelines.Length;
		}

		if ( _pipelines.Length > 1 )
		{
			int half = _pipelines.Length / 2;
			retries.Add( new ShaderBatch( _pipelines[..half], _files ) );
			retries.Add( new ShaderBatch( _pipelines[half..], _files ) );
			return true;
		}

		_pipelines[0].Finish( null, null, null );
		EmuLog.Write( LogCategory.Video, LogLevel.Error, $"Shader failed to compile: {_compilation.Exception?.InnerException?.Message}" );
		return true;
	}

	private Material CreateMaterial( Shader shader, ShaderProgram program )
	{
		Material material = Material.FromShader( shader ).CreateCopy();
		material.SetFeature( "F_VERTEX", _vertices[program.Vertex] );
		material.SetFeature( "F_PIXEL", _pixels[program.Pixel] );
		return material;
	}

	private async Task<ShaderFile> Compile( CancellationToken token )
	{
		string folder = $"switch_{ShaderProgram.Combine( _pipelines ):x16}";
		BaseFileSystem files = await GameTask.RunInThreadAsync( () => WriteFile( folder ) );
		Shader shader = await Shader.CompileFileAsync( files, $"{folder}/{FileName}", token );
		if ( shader is not { IsValid: true } )
			return null;

		ShaderFile file = new( shader );
		_files?.Add( file );
		return file;
	}

	private BaseFileSystem WriteFile( string folder )
	{
		BaseFileSystem files = FileSystem.CreateMemoryFileSystem();
		files.CreateDirectory( folder );
		files.WriteAllText( $"{folder}/{FileName}", _pipelines[0].Program.Compute is { } compute ? ShaderLibrary.ComputeHeader + ShaderLibrary.Complete( compute ) : WriteStages() );
		return files;
	}

	private string WriteStages()
	{
		StringBuilder text = new( ShaderLibrary.DrawHeader );
		text.Append( $"\nFeature( F_VERTEX, 0..{_vertices.Count - 1}, \"Program\" );\nFeature( F_PIXEL, 0..{_pixels.Count - 1}, \"Program\" );\n" );
		AddStage( text, 1, "VERTEX", _vertices );
		AddStage( text, 2, "PIXEL", _pixels );
		return text.ToString();
	}

	private static void AddStage( StringBuilder text, int stage, string name, Dictionary<string, int> programs )
	{
		text.Append( $"#if PROGRAM == {stage}\nStaticCombo( S_{name}, F_{name}, Sys( ALL ) );\n" );
		foreach ( (string program, int i) in programs )
			text.Append( $"#if S_{name} == {i}\n{ShaderLibrary.Complete( program )}\n#endif\n" );

		text.Append( "#endif\n" );
	}
}
