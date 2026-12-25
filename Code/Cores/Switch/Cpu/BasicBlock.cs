namespace Emulotl.Switch;

public sealed class BasicBlock
{
	public const int MaxLength = 128;

	public ulong Start;
	public ulong End;
	public Inst[] Insts;
	public int Hits;
	public long Since;
	public int Entry;
	public bool IsCovered;
	public bool IsRequested;
	public Region Region;

	public Flow Flow => Insts[^1].Flow;
}
