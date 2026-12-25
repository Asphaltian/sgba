namespace Emulotl.Switch;

public static class KernelResult
{
	public const uint Success = 0;
	public const uint InvalidSize = 1 | 101 << 9;
	public const uint InvalidAddress = 1 | 102 << 9;
	public const uint OutOfMemory = 1 | 104 << 9;
	public const uint HandleTableFull = 1 | 105 << 9;
	public const uint InvalidMemoryState = 1 | 106 << 9;
	public const uint InvalidPermission = 1 | 108 << 9;
	public const uint InvalidMemoryRange = 1 | 110 << 9;
	public const uint InvalidPriority = 1 | 112 << 9;
	public const uint InvalidCore = 1 | 113 << 9;
	public const uint InvalidHandle = 1 | 114 << 9;
	public const uint InvalidCombination = 1 | 116 << 9;
	public const uint TimedOut = 1 | 117 << 9;
	public const uint Cancelled = 1 | 118 << 9;
	public const uint OutOfRange = 1 | 119 << 9;
	public const uint InvalidEnum = 1 | 120 << 9;
	public const uint NotFound = 1 | 121 << 9;
	public const uint Busy = 1 | 122 << 9;
	public const uint SessionClosed = 1 | 123 << 9;
	public const uint InvalidState = 1 | 125 << 9;
	public const uint NotImplemented = 1 | 33 << 9;
}
