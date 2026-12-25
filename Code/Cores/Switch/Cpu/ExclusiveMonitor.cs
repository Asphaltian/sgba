using System.Threading;

namespace Emulotl.Switch;

public sealed class ExclusiveMonitor
{
	private const int GranuleBits = 4;
	private const int SlotBits = 10;
	private const int SlotSpacing = 16;
	private const uint SlotHash = 0x9E3779B9;

	private readonly int[] _versions = new int[SlotSpacing << SlotBits];

	private ref int GetVersion( ulong address ) => ref _versions[(int)((uint)(address >> GranuleBits) * SlotHash >> 32 - SlotBits) * SlotSpacing];

	public int Read( ulong address ) => GetVersion( address );

	public bool TryEnter( ulong address, int version ) => (version & 1) == 0 && Interlocked.CompareExchange( ref GetVersion( address ), version + 1, version ) == version;

	public void Enter( ulong address )
	{
		while ( !TryEnter( address, Read( address ) ) ) { }
	}

	public void Leave( ulong address ) => Interlocked.Increment( ref GetVersion( address ) );
}
