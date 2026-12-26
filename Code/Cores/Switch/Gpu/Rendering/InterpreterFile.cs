using System.Text;
using System.Threading.Tasks;

namespace Emulotl.Switch;

public sealed class InterpreterFile( int place )
{
	private const int StateLimit = 255;
	private const float IncludeCheckSeconds = 1.5f;

	private readonly string _name = $"interpreter{place}";
	private readonly BaseFileSystem _files = FileSystem.CreateMemoryFileSystem();
	private readonly Dictionary<RenderSettings, int> _states = new();
	private readonly StringBuilder _text = new();
	private Task<Shader> _compilation;
	private RealTimeSince _use;
	private ShaderFile _file;

	public bool IsNew => _compilation is null;

	public bool CanAdd( RenderSettings[] states )
		=> (IsNew || _compilation.IsCompleted && _use > IncludeCheckSeconds) && _states.Count + states.Length <= StateLimit;

	public Task<Shader> Compile( ShaderProgram program, RenderSettings[] states )
	{
		foreach ( RenderSettings state in states )
		{
			if ( _states.TryAdd( state, _states.Count + 1 ) )
				_text.Append( $"#if F_PIXEL == {_states.Count}\n{state.Describe()}#endif\n" );
		}

		return _compilation = Compile( program, _text.ToString(), IsNew );
	}

	public void Finish( ShaderProgram program, ShaderFiles files )
	{
		if ( _file is null )
			files.Add( _file = new ShaderFile( _compilation.Result ) );
		program.Finish( _file, 0, _states );
	}

	private async Task<Shader> Compile( ShaderProgram program, string states, bool isNew )
	{
		await GameTask.RunInThreadAsync( () => Write( program, states, isNew ) );
		Shader shader = await Shader.CompileFileAsync( _files, $"{ShaderBatch.Folder}/{_name}.shader" );
		_use = 0f;
		return shader;
	}

	private void Write( ShaderProgram program, string states, bool isNew )
	{
		string path = $"{ShaderBatch.Folder}/{_name}";
		if ( isNew )
		{
			_files.CreateDirectory( ShaderBatch.Folder );
			_files.WriteAllText( $"{path}.slangh", $"""
				#if PROGRAM == 1
				{ShaderLibrary.Complete( program.Vertex )}
				#endif
				#if PROGRAM == 2
				{ShaderLibrary.Complete( program.Pixel )}
				#endif

				""" );
			_files.WriteAllText( $"{path}.shader", $"""
				{ShaderLibrary.DrawHeader}
				Feature( F_PIXEL, 0..{StateLimit}, "State" );
				#if !F_PIXEL
				#include "{_name}.slangh"
				#elif PROGRAM == 2
				#include "{_name}.states.slangh"
				#endif

				""" );
		}

		_files.WriteAllText( $"{path}.states.slangh", states );
	}
}
