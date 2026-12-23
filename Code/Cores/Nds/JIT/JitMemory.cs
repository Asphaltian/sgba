namespace Emulotl.Nds;

public sealed class JitMemory
{
	public readonly uint[] Lines;
	public readonly List<JitBlock>[] Blocks;

	public JitMemory( int size )
	{
		Lines = new uint[size >> 9];
		Blocks = new List<JitBlock>[size >> 9];
	}

	public bool HasCode( uint offset ) => (Lines[offset >> 9] & (1u << (int)(offset >> 4))) != 0;

	public bool HasCode( uint offset, uint size )
	{
		for ( uint line = offset >> 4; line <= (offset + size - 1) >> 4; line++ )
		{
			if ( (Lines[line >> 5] & (1u << (int)line)) != 0 ) return true;
		}

		return false;
	}

	public void Add( JitBlock block )
	{
		uint start = block.CodeOffset >> 4;
		uint end = (block.CodeOffset + ((uint)block.Instrs.Length << block.Shift) - 1) >> 4;
		for ( uint line = start; line <= end; line++ )
		{
			uint range = line >> 5;
			Lines[range] |= 1u << (int)line;
			List<JitBlock> list = Blocks[range] ??= new List<JitBlock>();
			if ( !list.Contains( block ) ) list.Add( block );
		}
	}

	public void Remove( JitBlock block )
	{
		uint start = block.CodeOffset >> 9;
		uint end = (block.CodeOffset + ((uint)block.Instrs.Length << block.Shift) - 1) >> 9;
		for ( uint range = start; range <= end; range++ )
		{
			List<JitBlock> list = Blocks[range];
			list.Remove( block );
			Lines[range] = 0;
			foreach ( JitBlock other in list )
				Lines[range] |= Covered( other, range );
		}
	}

	private static uint Covered( JitBlock block, uint range )
	{
		uint start = Math.Max( block.CodeOffset, range << 9 ) >> 4;
		uint end = Math.Min( block.CodeOffset + ((uint)block.Instrs.Length << block.Shift) - 1, (range << 9) + 0x1FF ) >> 4;
		uint mask = 0;
		for ( uint line = start; line <= end; line++ )
			mask |= 1u << (int)line;
		return mask;
	}

	public static bool Overlaps( JitBlock block, uint line )
		=> line >= block.CodeOffset >> 4 && line <= (block.CodeOffset + ((uint)block.Instrs.Length << block.Shift) - 1) >> 4;
}
