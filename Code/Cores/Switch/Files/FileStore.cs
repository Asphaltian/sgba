using System.IO;

namespace Emulotl.Switch;

public readonly record struct FileEntry( string Name, bool IsFile, long Size );

public sealed class FileStore
{
	private readonly BaseFileSystem _files;
	private readonly string _root;
	private string _programPath;
	private byte[] _program;

	public FileStore( BaseFileSystem files, string root )
	{
		_files = files;
		_root = root;
		_files.CreateDirectory( root );
	}

	public void AddProgram( string path, byte[] data )
	{
		_programPath = path;
		_program = data;
		_files.CreateDirectory( Locate( path[..path.LastIndexOf( '/' )] ) );
	}

	public bool IsFile( string path ) => IsProgram( path ) || _files.FileExists( Locate( path ) );

	public bool IsDirectory( string path ) => _files.DirectoryExists( Locate( path ) );

	public uint CreateFile( string path, long size )
	{
		if ( IsFile( path ) || IsDirectory( path ) )
			return FileResult.AlreadyExists;
		if ( !IsDirectory( Parent( path ) ) )
			return FileResult.NotFound;

		using Stream stream = _files.OpenForWriting( Locate( path ) );
		stream.SetLength( size );
		return 0;
	}

	public uint DeleteFile( string path )
	{
		if ( IsProgram( path ) )
			return FileResult.Locked;
		if ( !IsFile( path ) )
			return FileResult.NotFound;

		_files.DeleteFile( Locate( path ) );
		return 0;
	}

	public uint CreateDirectory( string path )
	{
		if ( IsFile( path ) || IsDirectory( path ) )
			return FileResult.AlreadyExists;
		if ( !IsDirectory( Parent( path ) ) )
			return FileResult.NotFound;

		_files.CreateDirectory( Locate( path ) );
		return 0;
	}

	public uint DeleteDirectory( string path, bool isRecursive )
	{
		if ( !IsDirectory( path ) )
			return FileResult.NotFound;
		if ( !isRecursive && List( path, true, true ).Count > 0 )
			return FileResult.NotEmpty;

		_files.DeleteDirectory( Locate( path ), isRecursive );
		return 0;
	}

	public uint CleanDirectory( string path )
	{
		uint result = DeleteDirectory( path, true );
		if ( result == 0 )
			_files.CreateDirectory( Locate( path ) );
		return result;
	}

	public uint RenameFile( string source, string target )
	{
		if ( !IsFile( source ) )
			return FileResult.NotFound;
		if ( IsFile( target ) || IsDirectory( target ) )
			return FileResult.AlreadyExists;

		Copy( Locate( source ), Locate( target ) );
		return DeleteFile( source );
	}

	public uint RenameDirectory( string source, string target )
	{
		if ( !IsDirectory( source ) )
			return FileResult.NotFound;
		if ( IsFile( target ) || IsDirectory( target ) )
			return FileResult.AlreadyExists;

		string from = Locate( source );
		string to = Locate( target );
		_files.CreateDirectory( to );
		foreach ( string directory in _files.FindDirectory( from, "*", true ) )
			_files.CreateDirectory( $"{to}/{directory}" );
		foreach ( string file in _files.FindFile( from, "*", true ) )
			Copy( $"{from}/{file}", $"{to}/{file}" );
		_files.DeleteDirectory( from, true );
		return 0;
	}

	public IFileContent Open( string path, bool isWritable )
	{
		if ( IsProgram( path ) )
			return new MemoryFile( _program, null );

		string located = Locate( path );
		if ( !isWritable )
			return new StreamFile( _files.OpenRead( located ) );
		return new MemoryFile( _files.ReadAllBytes( located ).ToArray(), data => _files.Save( located, data ) );
	}

	public List<FileEntry> List( string path, bool withDirectories, bool withFiles )
	{
		List<FileEntry> entries = new();
		string located = Locate( path );
		if ( withDirectories )
		{
			foreach ( string name in _files.FindDirectory( located ) )
				entries.Add( new FileEntry( name, false, 0 ) );
		}

		if ( !withFiles )
			return entries;

		foreach ( string name in _files.FindFile( located ) )
			entries.Add( new FileEntry( name, true, _files.FileSize( $"{located}/{name}" ) ) );
		if ( _program != null && Parent( _programPath ).Equals( path, StringComparison.OrdinalIgnoreCase ) )
			entries.Add( new FileEntry( _programPath[(_programPath.LastIndexOf( '/' ) + 1)..], true, _program.Length ) );
		return entries;
	}

	private bool IsProgram( string path ) => string.Equals( path, _programPath, StringComparison.OrdinalIgnoreCase );

	private string Locate( string path ) => path == "/" ? _root : _root + path;

	private static string Parent( string path )
	{
		int end = path.LastIndexOf( '/' );
		return end <= 0 ? "/" : path[..end];
	}

	private void Copy( string source, string target )
	{
		using Stream from = _files.OpenRead( source );
		using Stream to = _files.OpenForWriting( target );
		from.CopyTo( to );
	}
}
