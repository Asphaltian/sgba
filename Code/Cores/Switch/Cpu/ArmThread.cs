using System.Runtime.CompilerServices;

namespace Emulotl.Switch;

public sealed class ArmThread
{
	public const int LR = 30;
	public const int SP = 31;
	public const int ZR = 32;
	public const int RegisterCount = 33;
	public const int VectorWords = 64;

	public readonly ulong[] X = new ulong[RegisterCount];
	public readonly ulong[] V = new ulong[VectorWords];
	public readonly GuestMemory Memory;

	public bool N;
	public bool Z;
	public bool C;
	public bool O;
	public bool Decision;

	public ulong PC;
	public long Left;

	public uint Fpcr;
	public uint Fpsr;
	public ulong TlsAddress;
	public ulong TpidrEl0;

	public ulong ExclusiveAddress = ulong.MaxValue;
	public ulong ExclusiveLow;
	public ulong ExclusiveHigh;
	public int ExclusiveVersion;

	public int PendingCall = -1;
	public long Deadline;
	public Frame Operands;
	public Inst[] Shared;
	public CallLink[] Links;
	public ulong CodeWritten = ulong.MaxValue;
	public CodeRunner Code;
	public int Depth;
	public Region Interrupted;

	private volatile int _order = 1;

	public ArmThread( GuestMemory memory )
	{
		Memory = memory;
	}

	public long Time => Deadline - Left;

	[MethodImpl( MethodImplOptions.AggressiveInlining )]
	public void Acquire() => _ = _order;

	public uint Nzcv
	{
		get => (N ? 1u << 31 : 0) | (Z ? 1u << 30 : 0) | (C ? 1u << 29 : 0) | (O ? 1u << 28 : 0);
		set
		{
			N = (value & 1u << 31) != 0;
			Z = (value & 1u << 30) != 0;
			C = (value & 1u << 29) != 0;
			O = (value & 1u << 28) != 0;
		}
	}
}
