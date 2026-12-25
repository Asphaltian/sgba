using System.Text;

namespace Emulotl.Switch;

public static class HomebrewLoader
{
	public const string CardFolder = "/switch";
	public const uint SystemVersion = 10 << 16 | 2 << 8;

	private const int ConfigSize = 0x1000;
	private const int ArgumentOffset = 0x800;
	private const int LoaderInfoOffset = 0xC00;
	private const ulong StackSize = 0x100000;
	private const int MainPriority = 0x2C;
	private const uint ExitProcess = 0xD40000E1;
	private const uint IsMandatory = 1;
	private const string LoaderInfo = "Emulotl";

	public static void Start( Kernel kernel, NroImage image, string fileName )
	{
		AddressSpace space = kernel.Space;
		GuestMemory memory = kernel.Memory;
		ulong bssEnd = ProgramMemory.Align( (ulong)(image.Writable.Offset + image.Writable.Size + image.BssSize) );
		ulong program = AddressSpace.Start;
		ProgramMemory.Check( space.Allocate( program, bssEnd, MemoryKind.ModuleCodeMutable, MemoryPermission.ReadWrite ) );
		memory.Write( program, image.Program );
		ProgramMemory.Check( space.Reprotect( program + (ulong)image.Text.Offset, ProgramMemory.Align( (ulong)image.Text.Size ),
			MemoryKind.ModuleCodeStatic, MemoryPermission.ReadExecute ) );
		ProgramMemory.Check( space.Reprotect( program + (ulong)image.ReadOnly.Offset, ProgramMemory.Align( (ulong)image.ReadOnly.Size ),
			MemoryKind.ModuleCodeStatic, MemoryPermission.Read ) );

		ulong stack = space.FindUnmapped( program + bssEnd, AddressSpace.CodeEnd, StackSize );
		ProgramMemory.Check( space.Allocate( stack, StackSize, MemoryKind.Stack, MemoryPermission.ReadWrite ) );
		ulong exit = space.FindUnmapped( stack + StackSize, AddressSpace.CodeEnd, GuestMemory.PageSize );
		ProgramMemory.Check( space.Allocate( exit, GuestMemory.PageSize, MemoryKind.CodeStatic, MemoryPermission.ReadExecute ) );
		memory.Write32( exit, ExitProcess );
		ulong config = space.FindUnmapped( exit + GuestMemory.PageSize, AddressSpace.CodeEnd, ConfigSize );
		ProgramMemory.Check( space.Allocate( config, ConfigSize, MemoryKind.CodeMutable, MemoryPermission.ReadWrite ) );

		GuestThread thread = kernel.CreateThread( program, config, stack + StackSize, MainPriority, 0 );
		thread.Cpu.X[1] = ulong.MaxValue;
		thread.Cpu.X[30] = exit;
		WriteConfig( kernel, config, kernel.Handles.Add( thread ), $"\"sdmc:{CardFolder}/{fileName}\"" );
		kernel.StartThread( thread );
	}

	private static void WriteConfig( Kernel kernel, ulong config, uint mainThread, string arguments )
	{
		GuestMemory memory = kernel.Memory;
		memory.Write( config + ArgumentOffset, Encoding.UTF8.GetBytes( arguments ) );
		memory.Write( config + LoaderInfoOffset, Encoding.UTF8.GetBytes( LoaderInfo ) );

		ulong at = config;
		Add( 1, IsMandatory, mainThread, 0 );
		Add( 5, IsMandatory, 0, config + ArgumentOffset );
		Add( 6, 0, Kernel.SupportedCalls( 0 ), Kernel.SupportedCalls( 64 ) );
		Add( 17, 0, Kernel.SupportedCalls( 128 ), 0 );
		Add( 7, IsMandatory, 0, 0 );
		Add( 10, IsMandatory, kernel.Handles.Add( kernel.Process ), 0 );
		Add( 14, 0, kernel.Entropy( 0 ), kernel.Entropy( 1 ) );
		Add( 16, 0, SystemVersion, 0 );
		Add( 0, 0, config + LoaderInfoOffset, (ulong)LoaderInfo.Length );

		void Add( uint key, uint flags, ulong first, ulong second )
		{
			memory.Write32( at, key );
			memory.Write32( at + 4, flags );
			memory.Write64( at + 8, first );
			memory.Write64( at + 16, second );
			at += 24;
		}
	}
}
