namespace Emulotl.Switch;

public sealed class CeltFrame
{
	public const int Bands = 21;
	public const int ShortLength = 120;
	public const int MaximumLength = 960;

	public readonly int[] Changes = new int[Bands];
	public readonly int[] Boosts = new int[Bands];
	public readonly int[] Limits = new int[Bands];
	public readonly byte[] Masks = new byte[2 * Bands];

	public OpusReader Reader { get; set; }
	public int Scale { get; set; }
	public int Channels { get; set; }
	public int First { get; set; }
	public int Last { get; set; }
	public bool IsTransient { get; set; }
	public CeltSpread Spread { get; set; }

	public int Length => ShortLength << Scale;
	public int Blocks => IsTransient ? 1 << Scale : 1;

	public int Edge( int band ) => CeltTables.Edges[band] << Scale;

	public int Width( int band ) => CeltTables.Edges[band + 1] - CeltTables.Edges[band] << Scale;
}

public enum CeltSpread
{
	None,
	Light,
	Normal,
	Aggressive,
}
