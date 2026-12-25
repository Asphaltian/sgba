using System.Threading;

namespace Emulotl.Switch;

public sealed class CodeCache
{
	private const int HotCount = 300;
	private const int PageSlots = GuestMemory.PageSize / 4;

	private readonly GuestMemory _memory;
	private readonly ArmDecoder _decoder = new();
	private readonly BasicBlock[][] _pages;
	private readonly List<int> _used = new();
	private readonly List<CodeRunner> _runners = new();
	private int _linkCount;
	private int _sharedCount;

	public Recompiler Recompiler { get; }
	public int Generation { get; private set; }
	public int HotLimit { get; set; } = HotCount;
	public int LinkCount => _linkCount;
	public Inst[] Shared { get; private set; } = [];

	public CodeCache( GuestMemory memory )
	{
		_memory = memory;
		_pages = new BasicBlock[memory.Map.Length][];
		Recompiler = new Recompiler( this, memory );
	}

	public CodeRunner CreateRunner()
	{
		CodeRunner runner = new( this );
		_runners.Add( runner );
		return runner;
	}

	public void Clear()
	{
		Generation++;
		Recompiler.Forget();
		foreach ( int page in _used )
			_pages[page] = null;
		_used.Clear();
		foreach ( CodeRunner runner in _runners )
			runner.Clear();
		_linkCount = 0;
		_sharedCount = 0;
	}

	public int ReserveLink() => Interlocked.Increment( ref _linkCount ) - 1;

	public int ReserveShared() => Interlocked.Increment( ref _sharedCount ) - 1;

	public void Add( Region region )
	{
		if ( Shared.Length < _sharedCount )
			Shared = [.. Shared, .. new Inst[_sharedCount * 2 - Shared.Length]];
		foreach ( (int place, Inst inst) in region.Shared )
			Shared[place] = inst;
	}

	public void Replace( Region region )
	{
		foreach ( CodeRunner runner in _runners )
			runner.Forget( region );
	}

	public BasicBlock Peek( ulong address )
	{
		ulong page = address >> GuestMemory.PageBits;
		return page < (ulong)_pages.Length ? _pages[(int)page]?[(int)(address & GuestMemory.PageMask) >> 2] : null;
	}

	public BasicBlock Get( ulong address )
	{
		if ( Peek( address ) is { } known )
			return known;
		if ( (address & 3) != 0 )
			throw new GuestFault( "Unaligned jump", address );

		lock ( _decoder )
		{
			if ( Peek( address ) is { } added )
				return added;

			BasicBlock block = Decode( _memory, _decoder, address );
			Register( block );
			Recompiler.Expect( block );
			return block;
		}
	}

	public static BasicBlock Decode( GuestMemory memory, ArmDecoder decoder, ulong start )
	{
		List<Inst> insts = new();
		ulong address = start;
		do
		{
			insts.Add( decoder.Decode( memory.Read32( address ), address ) );
			address += 4;
		}
		while ( insts[^1].Flow == Flow.None && insts.Count < BasicBlock.MaxLength && memory.IsMapped( address ) );

		return new BasicBlock { Start = start, End = address, Insts = insts.ToArray() };
	}

	public void Adopt( BasicBlock[] blocks )
	{
		foreach ( ref BasicBlock block in blocks.AsSpan() )
		{
			if ( Peek( block.Start ) is { } known )
				block = known;
			else
				Register( block );
			block.IsCovered = true;
		}
	}

	private void Register( BasicBlock block )
	{
		int page = (int)(block.Start >> GuestMemory.PageBits);
		if ( _pages[page] == null )
		{
			_pages[page] = new BasicBlock[PageSlots];
			_used.Add( page );
		}

		_pages[page][(int)(block.Start & GuestMemory.PageMask) >> 2] = block;
	}
}
