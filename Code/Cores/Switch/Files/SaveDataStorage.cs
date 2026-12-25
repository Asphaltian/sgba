using System.Buffers.Binary;

namespace Emulotl.Switch;

public enum SaveKind : byte
{
	System,
	Account,
	Delivery,
	Device,
	Temporary,
	Cache,
}

public sealed class SaveDataStorage
{
	private const string Root = "switch/save";
	private const int AccountSizeOffset = 0x3080;
	private const int DeviceSizeOffset = 0x3090;
	private const int TemporarySizeOffset = 0x3168;
	private const int CacheSizeOffset = 0x3170;

	private readonly BaseFileSystem _files;
	private readonly IProgram _program;

	public SaveDataStorage( BaseFileSystem files, IProgram program )
	{
		_files = files;
		_program = program;
		string temporary = GetFolder( program.SaveName, SaveKind.Temporary, 0 );
		if ( files.DirectoryExists( temporary ) )
			files.DeleteDirectory( temporary, true );
		if ( HasSize( AccountSizeOffset ) || program.Control.Length == 0 )
			Create( SaveKind.Account, 0 );
		if ( HasSize( DeviceSizeOffset ) )
			Create( SaveKind.Device, 0 );
		if ( HasSize( TemporarySizeOffset ) )
			Create( SaveKind.Temporary, 0 );
		if ( HasSize( CacheSizeOffset ) )
			Create( SaveKind.Cache, 0 );
	}

	public void Create( SaveKind kind, int index ) => _files.CreateDirectory( GetFolder( _program.SaveName, kind, index ) );

	public bool TryOpen( ulong program, SaveKind kind, int index, out FileStore store )
	{
		string name = program == 0 || program == _program.ProgramId ? _program.SaveName : program.ToString( "x16" );
		string folder = GetFolder( name, kind, index );
		store = kind is not (SaveKind.System or SaveKind.Delivery) && _files.DirectoryExists( folder ) ? new FileStore( _files, folder ) : null;
		return store is not null;
	}

	private bool HasSize( int offset ) => _program.Control.Length >= offset + sizeof( long ) && BinaryPrimitives.ReadInt64LittleEndian( _program.Control.AsSpan( offset ) ) > 0;

	private static string GetFolder( string name, SaveKind kind, int index ) => kind switch
	{
		SaveKind.Account => $"{Root}/{name}",
		SaveKind.Cache => $"{Root}/{name}_cache{index}",
		_ => $"{Root}/{name}_{kind.ToString().ToLowerInvariant()}",
	};
}
