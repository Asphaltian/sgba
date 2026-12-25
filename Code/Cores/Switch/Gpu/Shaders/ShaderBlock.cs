namespace Emulotl.Switch;

public enum ReturnKind : byte
{
	Synchronize,
	Break,
	Continue,
	Call,
}

public sealed record ReturnPoint( ReturnKind Kind, int Address, ReturnPoint Parent );

public sealed class ShaderBlock
{
	public int Address { get; init; }
	public ReturnPoint Returns { get; init; }
	public List<ShaderInstruction> Instructions { get; } = new();
	public ShaderInstruction? Branch { get; set; }
	public uint? Selector { get; init; }
	public ShaderBlock Taken { get; set; }
	public ShaderBlock Next { get; set; }
	public List<ShaderBlock> Sources { get; } = new();

	public int Order { get; set; } = -1;
	public ShaderBlock Dominator { get; set; }
	public ShaderLoop Loop { get; set; }
	public List<ShaderBlock> Children { get; } = new();

	public RegisterSet Used;
	public RegisterSet Defined;
	public RegisterSet LiveAfter;

	public bool IsLoopHeader => Loop?.Header == this;

	public bool IsMerge
	{
		get
		{
			int count = 0;
			foreach ( ShaderBlock source in Sources )
				count += source.Order < Order ? 1 : 0;
			return count > 1;
		}
	}

	public bool IsInside( ShaderLoop loop )
	{
		for ( ShaderLoop current = Loop; current is not null; current = current.Parent )
		{
			if ( current == loop )
				return true;
		}

		return false;
	}

	public bool IsDominatedBy( ShaderBlock other )
	{
		ShaderBlock current = this;
		while ( current is not null && current.Order > other.Order )
			current = current.Dominator;
		return current == other;
	}
}

public sealed class ShaderLoop
{
	public ShaderBlock Header { get; init; }
	public ShaderLoop Parent { get; set; }
	public HashSet<ShaderBlock> Blocks { get; } = new();
}
