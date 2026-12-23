using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Threading;

namespace Emulotl.Nds;

public sealed class ARMJIT
{
	private const int HotCount = 2048;
	private const int MaxRetired = 2048;
	private const ushort Unavailable = ushort.MaxValue;
	private const uint CodeChanged = 0x10000;

	private sealed class Page
	{
		public readonly JitBlock[] Blocks = new JitBlock[2048];
		public readonly ushort[] Heat = new ushort[2048];
	}

	private readonly NDS NDS;

	[SkipHotload] private Page[][] _pages;
	[SkipHotload] private JitCompiler _compiler;
	[SkipHotload] private Dictionary<int, JitBlock> _retired;
	[SkipHotload] private List<JitBlock> _installed;
	[SkipHotload] private ConcurrentQueue<JitBlock> _requests;
	[SkipHotload] private ConcurrentQueue<JitBlock> _finished;
	[SkipHotload] private JitBlock[] _current;
	private int _working;
	private uint _jumpAddr;
	private int _mapping;

	[SkipHotload] public JitMemory MainRAM;
	[SkipHotload] public JitMemory SharedWRAM;
	[SkipHotload] public JitMemory ARM7WRAM;
	[SkipHotload] public JitMemory ITCM;

	public ARMJIT( NDS nds )
	{
		NDS = nds;
		Reset();
	}

	public void Reset()
	{
		_pages = [new Page[0x4000], new Page[0x4000]];
		_compiler = new JitCompiler( NDS );
		_retired ??= new Dictionary<int, JitBlock>();
		_requests = new ConcurrentQueue<JitBlock>();
		_finished = new ConcurrentQueue<JitBlock>();
		_installed = new List<JitBlock>();
		_current = new JitBlock[2];
		_working = 0;

		MainRAM = new JitMemory( NdsConstants.MainRamSize );
		SharedWRAM = new JitMemory( NdsConstants.SharedWramSize );
		ARM7WRAM = new JitMemory( NdsConstants.Arm7WramSize );
		ITCM = new JitMemory( NdsConstants.Arm9ItcmSize );
	}

	public void Update()
	{
		if ( _pages == null )
			Reset();

		while ( _finished.TryDequeue( out JitBlock block ) )
			Install( block );
	}

	public bool Execute( ARM cpu )
	{
		bool thumb = (cpu.CPSR & 0x20) != 0;
		uint addr = cpu.R[15] - (thumb ? 2u : 4u);
		if ( addr >= 0x04000000 && addr < 0xFFFF0000 )
			return false;

		Page page = _pages[cpu.Num][(addr >> 12) & 0x3FFF] ??= new Page();
		uint slot = (addr >> 1) & 0x7FF;
		JitBlock block = page.Blocks[slot];
		if ( block == null )
		{
			if ( page.Heat[slot] != Unavailable && ++page.Heat[slot] >= HotCount )
				Request( cpu, addr, thumb );
			return false;
		}

		int index = (int)(addr - block.StartAddr) >> block.Shift;
		if ( (uint)index >= (uint)block.Length || block.Thumb != thumb || block.CodeTiming != cpu.RegionCodeCycles )
			return false;
		if ( cpu.IRQ != 0 && (cpu.CPSR & 0x80) == 0 || block.PrivilegedOnly && (cpu.CPSR & 0x1F) == 0x10 )
			return false;

		uint mask = thumb ? 0xFFFFu : 0xFFFFFFFF;
		if ( ((cpu.NextInstr[0] ^ block.Instrs[index]) & mask) != 0 || ((cpu.NextInstr[1] ^ block.Instrs[index + 1]) & mask) != 0 )
			return false;

		cpu.StopExecution &= ~CodeChanged;
		Run( cpu, block, index );
		cpu.StopExecution &= ~CodeChanged;
		return true;
	}

	private void Run( ARM cpu, JitBlock block, int index )
	{
		_current[cpu.Num] = block;
		long state = cpu.Budget | (long)index;

		while ( true )
		{
			state = block.Run( cpu, state );
			if ( (state & JitSteps.Live) != 0 )
				return;

			index = (int)state & 0xFF;
			if ( index == JitSteps.Indirect )
			{
				bool thumb = (cpu.CPSR & 0x20) != 0;
				block = Find( cpu, _jumpAddr, thumb, cpu.RegionCodeCycles );
				if ( block == null || block.PrivilegedOnly && (cpu.CPSR & 0x1F) == 0x10 )
				{
					cpu.Budget = state;
					cpu.R[15] = _jumpAddr + (thumb ? 2u : 4u);
					cpu.FillPipeline();
					return;
				}

				index = (int)(_jumpAddr - block.StartAddr) >> block.Shift;
				state = (state & ~0xFFL) | (long)index;
				_current[cpu.Num] = block;
			}
			else if ( index >= block.Length )
			{
				bool jumped = index != block.Length;
				if ( !jumped && (state & JitSteps.Pending) != 0 )
				{
					Store( cpu, block, index );
					return;
				}

				ref JitLink link = ref jumped ? ref block.Links[index - JitSteps.LinkBase] : ref block.Next;
				if ( jumped )
				{
					cpu.RegionCodeCycles = link.CodeTiming;
					if ( link.Thumb ) cpu.CPSR |= 0x20;
					else cpu.CPSR &= ~0x20u;
					if ( cpu.Num != 0 )
					{
						cpu.CodeRegion = link.Addr >> 24;
						cpu.CodeCycles = (int)(link.Addr >> 15);
					}
				}

				JitBlock target = link.Target;
				if ( target == null || !target.Valid )
				{
					target = Find( cpu, link.Addr, link.Thumb, link.CodeTiming );
					link.Target = target;
				}

				if ( target == null || target.PrivilegedOnly && (cpu.CPSR & 0x1F) == 0x10 )
				{
					cpu.Budget = state;
					if ( jumped )
					{
						cpu.R[15] = link.Addr + (link.Thumb ? 2u : 4u);
						cpu.FillPipeline();
					}
					else
					{
						Store( cpu, block, index );
					}
					return;
				}

				index = (int)(link.Addr - target.StartAddr) >> target.Shift;
				state = (state & ~0xFFL) | (long)index;
				block = target;
				_current[cpu.Num] = block;
			}

			if ( (state & (JitSteps.Stop | JitSteps.Pending)) != 0 )
			{
				if ( (state & JitSteps.Pending) == 0 ) cpu.Budget = state;
				Store( cpu, block, index );
				return;
			}
		}
	}

	private JitBlock Find( ARM cpu, uint addr, bool thumb, int timing )
	{
		if ( addr >= 0x04000000 && addr < 0xFFFF0000 )
			return null;

		JitBlock block = _pages[cpu.Num][(addr >> 12) & 0x3FFF]?.Blocks[(addr >> 1) & 0x7FF];
		if ( block == null || block.Thumb != thumb || block.CodeTiming != timing )
			return null;
		return addr - block.StartAddr < (uint)block.Length << block.Shift ? block : null;
	}

	public bool Jump( ARM cpu, uint addr, out int cycles, out int numC )
	{
		bool thumb = (addr & 1) != 0;
		addr &= thumb ? ~1u : ~3u;

		if ( cpu is ARMv5 arm9 )
		{
			cycles = 0;
			numC = 0;
			if ( (arm9.PU_Map[addr >> 12] & 0x04) == 0 )
				return false;

			int timing = arm9.MemTimings[(addr >> 12) << 2];
			cycles = arm9.JumpCycles( addr, thumb, timing );
			numC = thumb && (addr & 2) == 0 ? 0 : arm9.FetchCycles( addr + (thumb ? 2u : 4u), false, timing );
			cpu.RegionCodeCycles = timing;
		}
		else
		{
			int width = thumb ? 0 : 2;
			cycles = NDS.ARM7MemTimings[addr >> 15, width] + NDS.ARM7MemTimings[addr >> 15, width + 1];
			numC = 0;
			cpu.CodeRegion = addr >> 24;
			cpu.CodeCycles = (int)(addr >> 15);
		}

		if ( thumb ) cpu.CPSR |= 0x20;
		else cpu.CPSR &= ~0x20u;
		_jumpAddr = addr;
		return true;
	}

	private static void Store( ARM cpu, JitBlock block, int index )
	{
		uint addr = block.AddrOf( index );
		uint next = block.Instrs[index + 1];

		if ( block.Thumb && cpu.Num == 0 && (addr & 2) != 0 )
			next |= block.Instrs[index + 2] << 16;

		cpu.R[15] = addr + (block.Thumb ? 2u : 4u);
		cpu.NextInstr[0] = block.Instrs[index];
		cpu.NextInstr[1] = next;
		cpu.SetupCodeMem( addr );
	}

	public long Interpret( ARM cpu, long state )
	{
		cpu.Budget = state;
		Store( cpu, _current[cpu.Num], (int)state & 0xFF );
		cpu.Step();
		return JitSteps.Live;
	}

	public long Continue( ARM cpu, long state )
	{
		JitBlock block = _current[cpu.Num];
		int index = (int)state & 0xFF;
		Interpret( cpu, state );
		return cpu.R[15] == block.AddrOf( index + 2 ) ? JitSteps.FinishSlow( cpu, index, cpu.Cycles ) : JitSteps.Live;
	}

	private void Request( ARM cpu, uint addr, bool thumb )
	{
		Page[] pages = _pages[cpu.Num];
		JitBlock block = _compiler.Decode( cpu, addr, thumb, taken =>
		{
			Page page = pages[(taken >> 12) & 0x3FFF];
			uint slot = (taken >> 1) & 0x7FF;
			return page != null && (page.Blocks[slot] != null || page.Heat[slot] == Unavailable);
		} );

		if ( block == null )
		{
			pages[(addr >> 12) & 0x3FFF].Heat[(addr >> 1) & 0x7FF] = Unavailable;
			return;
		}

		if ( _retired.TryGetValue( block.Key, out JitBlock old ) && old.SameCode( block ) )
		{
			block.Run = old.Run;
			block.Mapping = _mapping;
			Install( block );
			return;
		}

		block.Mapping = _mapping;
		SetHeat( block, Unavailable );
		_requests.Enqueue( block );
		if ( Interlocked.CompareExchange( ref _working, 1, 0 ) == 0 )
			_ = GameTask.RunInThreadAsync( Work );
	}

	private void Work()
	{
		ConcurrentQueue<JitBlock> requests = _requests;
		ConcurrentQueue<JitBlock> finished = _finished;

		do
		{
			while ( requests.TryDequeue( out JitBlock block ) )
			{
				try
				{
					block.Run = JitCompiler.Load( block.Ops );
					block.Run( null, 0xFFFF );
					finished.Enqueue( block );
				}
				catch ( Exception e )
				{
					Platform.Log( LogLevel.Error, $"JIT: block {block.StartAddr:X8} failed to compile: {e.Message}" );
				}
			}

			Interlocked.Exchange( ref _working, 0 );
		}
		while ( !requests.IsEmpty && Interlocked.CompareExchange( ref _working, 1, 0 ) == 0 );
	}

	private void Install( JitBlock block )
	{
		SetHeat( block, 0 );

		if ( block.Mapping != _mapping || !_compiler.StillMapped( block ) || !block.Matches() )
		{
			Retire( block );
			return;
		}

		Page[] pages = _pages[block.Num];
		for ( int i = 0; i < block.Length; i++ )
		{
			uint addr = block.AddrOf( i );
			Page page = pages[(addr >> 12) & 0x3FFF] ??= new Page();
			page.Blocks[(addr >> 1) & 0x7FF] = block;
		}

		block.Valid = true;
		block.Code?.Add( block );
		_installed.Add( block );
	}

	private void Retire( JitBlock block )
	{
		if ( _retired.Count >= MaxRetired )
			_retired.Clear();
		_retired[block.Key] = block;
	}

	private void SetHeat( JitBlock block, ushort heat )
	{
		Page[] pages = _pages[block.Num];
		for ( int i = 0; i < block.Length; i++ )
		{
			uint addr = block.AddrOf( i );
			Page page = pages[(addr >> 12) & 0x3FFF] ??= new Page();
			page.Heat[(addr >> 1) & 0x7FF] = heat;
		}
	}

	private void Remove( JitBlock block )
	{
		Page[] pages = _pages[block.Num];
		for ( int i = 0; i < block.Length; i++ )
		{
			uint addr = block.AddrOf( i );
			uint slot = (addr >> 1) & 0x7FF;
			Page page = pages[(addr >> 12) & 0x3FFF];
			if ( page.Blocks[slot] == block ) page.Blocks[slot] = null;
			page.Heat[slot] = 0;
		}

		block.Valid = false;
		block.Code?.Remove( block );
		_installed.Remove( block );
		Retire( block );

		NDS.ARM9.StopExecution |= CodeChanged;
		NDS.ARM7.StopExecution |= CodeChanged;
	}

	[MethodImpl( MethodImplOptions.AggressiveInlining )]
	public void Written( JitMemory memory, uint offset )
	{
		if ( memory.HasCode( offset ) )
			InvalidateByAddr( memory, offset );
	}

	private void InvalidateByAddr( JitMemory memory, uint offset )
	{
		List<JitBlock> list = memory.Blocks[offset >> 9];
		for ( int i = list.Count - 1; i >= 0; i-- )
		{
			if ( JitMemory.Overlaps( list[i], offset >> 4 ) )
				Remove( list[i] );
		}
	}

	public void InvalidateRegion( uint region )
	{
		if ( _installed == null )
			return;

		_mapping++;

		for ( int i = _installed.Count - 1; i >= 0; i-- )
		{
			if ( _installed[i].StartAddr >> 24 == region )
				Remove( _installed[i] );
		}

		ForgetHeat( _pages[0] );
		ForgetHeat( _pages[1] );
	}

	public void InvalidateARM9()
	{
		if ( _installed == null )
			return;

		_mapping++;

		for ( int i = _installed.Count - 1; i >= 0; i-- )
		{
			if ( _installed[i].Num == 0 )
				Remove( _installed[i] );
		}

		ForgetHeat( _pages[0] );
	}

	private static void ForgetHeat( Page[] pages )
	{
		foreach ( Page page in pages )
		{
			if ( page != null ) Array.Clear( page.Heat );
		}
	}
}
