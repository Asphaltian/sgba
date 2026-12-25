namespace Emulotl.Switch;

public interface IProgram
{
	string SaveName { get; }

	byte[] CodeId { get; }

	long MemorySize { get; }

	ulong ProgramId { get; }

	IFileContent Files { get; }

	byte[] Control { get; }

	void Start( SwitchConsole console );
}
