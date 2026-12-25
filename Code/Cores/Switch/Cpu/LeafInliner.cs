namespace Emulotl.Switch;

public sealed class LeafInliner
{
	private const int SiteShift = 48;
	private const int ColdLength = 12;
	private const int HotLength = 32;
	private const int MaxAdded = 256;
	private const uint SetLink = 0x1000003E;
	private const uint Nop = 0xD503201F;
	private const uint Jump = 0x14000000;

	private readonly GuestMemory _memory;
	private readonly ArmDecoder _decoder;
	private readonly int _maxLength;
	private readonly List<BasicBlock> _leaves = new();
	private int _added;
	private int _sites;

	public BasicBlock[] Blocks { get; }

	public LeafInliner( BasicBlock[] blocks, bool isHot, GuestMemory memory, ArmDecoder decoder )
	{
		_memory = memory;
		_decoder = decoder;
		_maxLength = isHot ? HotLength : ColdLength;
		BasicBlock[] callers = blocks.Select( Expand ).ToArray();
		Blocks = [.. callers, .. _leaves];
	}

	public static ulong GetAddress( ulong address ) => address & (1UL << SiteShift) - 1;

	public static bool IsDirectCall( in Inst inst ) => TypeTree.TryGet( inst.Op.Type, out TypeTree.Node node ) && node.Definition == typeof( CallTo<,> );

	private BasicBlock Expand( BasicBlock block )
	{
		if ( !IsDirectCall( block.Insts[^1] ) || !TryRead( block.Insts[^1].Imm, out List<BasicBlock> leaf ) )
			return block;

		ulong back = block.End;
		Inst[] insts = [.. block.Insts];
		insts[^1] = _decoder.Decode( SetLink, back - 4 );
		if ( leaf.Count == 1 )
		{
			insts = [.. insts, .. leaf[0].Insts];
			insts[^1] = _decoder.Decode( Nop, back );
			return new BasicBlock { Start = block.Start, Insts = insts, End = back };
		}

		ulong site = (ulong)++_sites << SiteShift;
		foreach ( BasicBlock part in leaf )
		{
			ref Inst last = ref part.Insts[^1];
			if ( last.Flow == Flow.Indirect )
				last = _decoder.Decode( Jump, part.Start ) with { Imm = back };
			else
				last.Imm |= site;
			_leaves.Add( new BasicBlock { Start = part.Start | site, Insts = part.Insts, End = part.End | site } );
		}

		return new BasicBlock { Start = block.Start, Insts = insts, End = leaf[0].Start | site };
	}

	private bool TryRead( ulong start, out List<BasicBlock> leaf )
	{
		leaf = new();
		List<ulong> starts = [start];
		int length = 0;
		for ( int i = 0; i < starts.Count; i++ )
		{
			List<Inst> insts = new();
			ulong address = starts[i];
			do
			{
				if ( ++length > _maxLength || !_memory.IsMapped( address ) )
					return false;

				insts.Add( _decoder.Decode( _memory.Read32( address ), address ) );
				if ( !IsAllowed( insts[^1], address ) )
					return false;
				address += 4;
			}
			while ( insts[^1].Flow == Flow.None );

			leaf.Add( new BasicBlock { Start = starts[i], Insts = insts.ToArray(), End = address } );
			if ( insts[^1].Flow is Flow.Jump or Flow.Conditional && !starts.Contains( insts[^1].Imm ) )
				starts.Add( insts[^1].Imm );
			if ( insts[^1].Flow == Flow.Conditional && !starts.Contains( address ) )
				starts.Add( address );
		}

		if ( _added + length > MaxAdded )
			return false;

		_added += length;
		return true;
	}

	private static bool IsAllowed( in Inst inst, ulong address )
	{
		if ( inst.Op.IsShared )
			return false;

		return inst.Flow switch
		{
			Flow.None => inst.D != ArmThread.LR && inst.N != ArmThread.LR && inst.A != ArmThread.LR && inst.M != ArmThread.LR,
			Flow.Jump or Flow.Conditional => inst.Imm > address,
			Flow.Indirect => inst.N == ArmThread.LR,
			_ => false,
		};
	}
}
