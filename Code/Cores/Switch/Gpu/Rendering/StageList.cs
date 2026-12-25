using System.Text;

namespace Emulotl.Switch;

public sealed class StageList
{
	public Dictionary<string, int> Vertices { get; } = new();
	public Dictionary<string, Dictionary<RenderSettings, int>> Pixels { get; } = new();

	private readonly Dictionary<RenderSettings, string> _states;
	private readonly int _pixelCount;

	public StageList( ShaderProgram[] programs )
	{
		_states = programs.SelectMany( program => program.States ).Distinct().ToDictionary( state => state, state => state.Describe() );
		foreach ( ShaderProgram program in programs )
			Vertices.TryAdd( program.Vertex, Vertices.Count );
		foreach ( IGrouping<string, ShaderProgram> group in programs.GroupBy( program => program.Pixel ) )
		{
			Dictionary<RenderSettings, int> places = Pixels[group.Key] = new();
			foreach ( RenderSettings state in group.SelectMany( program => program.States ).Distinct().OrderBy( state => _states[state], StringComparer.Ordinal ) )
				places[state] = _pixelCount++;
		}
	}

	public string Declare() => $"""
		{ShaderLibrary.DrawHeader}
		Feature( F_VERTEX, 0..{Vertices.Count - 1}, "Program" );
		Feature( F_PIXEL, 0..{_pixelCount - 1}, "Program" );
		#if PROGRAM == 1
		StaticCombo( S_VERTEX, F_VERTEX, Sys( ALL ) );
		#endif
		#if PROGRAM == 2
		StaticCombo( S_PIXEL, F_PIXEL, Sys( ALL ) );
		#endif

		""";

	public string Write()
	{
		StringBuilder text = new( "#if PROGRAM == 1\n" );
		foreach ( (string program, int i) in Vertices )
			text.Append( $"#if S_VERTEX == {i}\n{ShaderLibrary.Complete( program )}\n#endif\n" );
		text.Append( "#endif\n#if PROGRAM == 2\n" );
		foreach ( (string program, Dictionary<RenderSettings, int> places) in Pixels )
		{
			foreach ( (RenderSettings state, int i) in places )
				text.Append( $"#if S_PIXEL == {i}\n{_states[state]}#endif\n" );
			text.Append( $"#if S_PIXEL >= {places.Values.Min()} && S_PIXEL <= {places.Values.Max()}\n{ShaderLibrary.Complete( program )}\n#endif\n" );
		}

		return text.Append( "#endif\n" ).ToString();
	}
}
