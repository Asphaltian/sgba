using System.IO;

namespace Emulotl.Switch;

public sealed class GameProgram : IProgram
{
	private const string MetaName = "main.npdm";
	private const int LibraryCount = 10;

	private readonly PartitionFile _modules;
	private readonly ProgramMeta _meta;
	private readonly List<byte> _codeId = new();

	public string SaveName => ProgramId.ToString( "x16" );

	public byte[] CodeId => _codeId.ToArray();

	public long MemorySize => AddressSpace.ApplicationSize + AddressSpace.SystemSize + GuestMemory.PageSize;

	public ulong ProgramId => _meta.ProgramId;

	public IFileContent Files { get; }

	public byte[] Control { get; }

	public GameProgram( GamePackage package, GamePackage update )
	{
		ContentArchive game = package.Find( ContentKind.Program ) ?? throw new InvalidDataException( "The package holds no game code" );
		ContentArchive program = update?.Find( ContentKind.Program ) ?? game;
		_modules = program.OpenPartition( 0 ) ?? throw new InvalidDataException( "The package holds no game code" );
		_meta = new ProgramMeta( FileReading.ReadAll( _modules.Find( MetaName ) ) );
		Files = program.OpenFiles( game );
		GamePackage described = update?.Find( ContentKind.Control ) is null ? package : update;
		Control = GameAssets.OpenControl( described )?.Find( GameAssets.ControlName ) is { } control ? FileReading.ReadAll( control ) : [];
	}

	public void Start( SwitchConsole console )
	{
		Kernel kernel = console.Kernel;
		kernel.ProgramId = ProgramId;
		kernel.Space.Configure( _meta );
		ulong end = Load( kernel, "rtld", AddressSpace.Start );
		end = Load( kernel, "main", end );
		for ( int i = 0; i < LibraryCount; i++ )
			end = Load( kernel, $"subsdk{i}", end );
		end = Load( kernel, "sdk", end );

		ulong stackSize = ProgramMemory.Align( (ulong)_meta.StackSize );
		ulong stack = kernel.Space.FindUnmapped( end, AddressSpace.CodeEnd, stackSize );
		ProgramMemory.Check( kernel.Space.Allocate( stack, stackSize, MemoryKind.Stack, MemoryPermission.ReadWrite ) );
		GuestThread thread = kernel.CreateThread( AddressSpace.Start, 0, stack + stackSize, _meta.Priority, _meta.Core );
		thread.Cpu.X[1] = kernel.Handles.Add( thread );
		kernel.StartThread( thread );
	}

	private ulong Load( Kernel kernel, string name, ulong address )
	{
		if ( _modules.Find( name ) is not { } file )
			return address;

		NsoImage image = new( FileReading.ReadAll( file ) );
		_codeId.AddRange( image.Id );
		AddressSpace space = kernel.Space;
		ulong writable = address + (ulong)image.Writable.Address;
		ulong readOnly = address + (ulong)image.ReadOnly.Address;
		ulong end = ProgramMemory.Align( writable + (ulong)image.Writable.Data.Length + (ulong)image.BssSize );
		ProgramMemory.Check( space.Allocate( address, end - address, MemoryKind.CodeMutable, MemoryPermission.ReadWrite ) );
		kernel.Memory.Write( address, image.Text.Data );
		kernel.Memory.Write( readOnly, image.ReadOnly.Data );
		kernel.Memory.Write( writable, image.Writable.Data );
		ProgramMemory.Check( space.Reprotect( address, readOnly - address, MemoryKind.CodeStatic, MemoryPermission.ReadExecute ) );
		ProgramMemory.Check( space.Reprotect( readOnly, writable - readOnly, MemoryKind.CodeStatic, MemoryPermission.Read ) );
		return end;
	}
}
