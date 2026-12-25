namespace Emulotl.Switch;

public enum MemoryKind : byte
{
	Unmapped = 0x0,
	CodeStatic = 0x3,
	CodeMutable = 0x4,
	Heap = 0x5,
	Shared = 0x6,
	ModuleCodeStatic = 0x8,
	ModuleCodeMutable = 0x9,
	Stack = 0xB,
	ThreadLocal = 0xC,
	TransferIsolated = 0xD,
	Transfer = 0xE,
	Reserved = 0x10,
	CodeReadOnly = 0x14,
	CodeWritable = 0x15,
}

[Flags]
public enum MemoryPermission : byte
{
	None = 0,
	Read = 1,
	Write = 2,
	Execute = 4,
	ReadWrite = Read | Write,
	ReadExecute = Read | Execute,
}

[Flags]
public enum MemoryAttributes : byte
{
	None = 0,
	Borrowed = 1,
	IpcMapped = 2,
	DeviceMapped = 4,
	Uncached = 8,
	PermissionLocked = 16,
}

public struct MemoryBlock
{
	public ulong Address;
	public ulong Size;
	public MemoryKind Kind;
	public MemoryPermission Permission;
	public MemoryAttributes Attributes;

	public readonly ulong End => Address + Size;

	public readonly bool IsData => Kind is MemoryKind.CodeMutable or MemoryKind.Heap or MemoryKind.ModuleCodeMutable;

	public readonly bool IsPlain => Permission == MemoryPermission.ReadWrite && Attributes == MemoryAttributes.None;

	public readonly bool Matches( in MemoryBlock other ) => Kind == other.Kind && Permission == other.Permission && Attributes == other.Attributes;
}

public readonly record struct PageRun( int Start, int Count );
