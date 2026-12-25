namespace Emulotl.Switch;

[Flags]
public enum MacroblockKind : byte
{
	Inter = 0,
	IntraSmall = 1,
	IntraLarge = 2,
	IntraRaw = 4,
	Intra = IntraSmall | IntraLarge | IntraRaw,
	Skipped = 8,
	Direct = 16,
	LargeTransform = 32,
}

public sealed class MacroblockGrid
{
	public const int CountsPerMacroblock = 24;
	public const int DefaultMode = 2;

	public readonly int Width;
	public readonly int Height;
	public readonly int[] Slices;
	public readonly MacroblockKind[] Kinds;
	public readonly byte[] Patterns;
	public readonly byte[] Quantizers;
	public readonly byte[] ChromaModes;
	public readonly byte[] ConstantFlags;
	public readonly ushort[] CodedBlocks;
	public readonly byte[] Counts;
	public readonly sbyte[] Modes;
	public readonly byte[] DeblockingModes;
	public readonly sbyte[] AlphaOffsets;
	public readonly sbyte[] BetaOffsets;
	public readonly ushort[][] Differences;
	public readonly bool[][] HasLaterReference;

	public MacroblockGrid( int width, int height )
	{
		Width = width;
		Height = height;
		int count = width * height;
		Slices = new int[count];
		Kinds = new MacroblockKind[count];
		Patterns = new byte[count];
		Quantizers = new byte[count];
		ChromaModes = new byte[count];
		ConstantFlags = new byte[count];
		CodedBlocks = new ushort[count];
		Counts = new byte[count * CountsPerMacroblock];
		Modes = new sbyte[count * 16];
		DeblockingModes = new byte[count];
		AlphaOffsets = new sbyte[count];
		BetaOffsets = new sbyte[count];
		Differences = [new ushort[count * 16], new ushort[count * 16]];
		HasLaterReference = [new bool[count * 4], new bool[count * 4]];
	}

	public void Clear()
	{
		Array.Fill( Slices, -1 );
		Array.Fill( Modes, (sbyte)DefaultMode );
		Array.Clear( Kinds );
		Array.Clear( Patterns );
		Array.Clear( ChromaModes );
		Array.Clear( ConstantFlags );
		Array.Clear( CodedBlocks );
		Array.Clear( Counts );
		for ( int list = 0; list < 2; list++ )
		{
			Array.Clear( Differences[list] );
			Array.Clear( HasLaterReference[list] );
		}
	}
}
