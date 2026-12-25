namespace Emulotl.Switch;

public sealed class ShaderProgram
{
	private const ulong HashStart = 0xCBF29CE484222325;
	private const ulong HashPrime = 0x100000001B3;

	public string Vertex { get; init; }
	public string Pixel { get; init; }
	public string Compute { get; init; }
	public ulong Hash { get; }

	private ShaderProgram( params ReadOnlySpan<string> texts )
	{
		ulong hash = HashStart;
		foreach ( string text in texts )
		{
			foreach ( char letter in text )
				hash = (hash ^ letter) * HashPrime;
			hash = (hash ^ char.MaxValue) * HashPrime;
		}

		Hash = hash;
	}

	public static ShaderProgram ForDraw( string vertex, string pixel ) => new( vertex, pixel ) { Vertex = vertex, Pixel = pixel };

	public static ShaderProgram ForCompute( string compute ) => new( compute ) { Compute = compute };

	public static ulong Combine( IEnumerable<Pipeline> pipelines )
	{
		ulong hash = HashStart;
		foreach ( Pipeline pipeline in pipelines )
			hash = (hash ^ pipeline.Hash) * HashPrime ^ hash >> 31;
		return hash;
	}
}
