using System.IO;

namespace Emulotl.Switch;

public static class ProgramMemory
{
	public static ulong Align( ulong size ) => size + GuestMemory.PageMask & ~(ulong)GuestMemory.PageMask;

	public static void Check( uint result )
	{
		if ( result != KernelResult.Success )
			throw new InvalidDataException( $"The program does not fit in memory (0x{result:X})" );
	}
}
