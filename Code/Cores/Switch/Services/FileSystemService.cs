using System.Buffers.Binary;
using System.Text;

namespace Emulotl.Switch;

public sealed class FileSystemProxy( SwitchConsole console ) : Service
{
	private uint _logMode;

	public override uint Handle( IpcCall call )
	{
		switch ( call.Command )
		{
			case 1:
			case 21:
			case 22:
			case 23:
			case 25:
			case 28:
			case 32:
			case 1003:
			case 1006:
				return 0;
			case 18:
				return Open( call, new FileSystemService( console.Card ) );
			case 51:
			case 53:
				return OpenSaveData( call );
			case 27:
				return Reply( call, true );
			case 200:
				return console.Program.Files is { } files ? Open( call, new StorageService( console.Reader, files ) ) : FileResult.NoData;
			case 2:
			case 52:
			case 201:
			case 203:
				return FileResult.NoData;
			case 202:
				call.ReadByte();
				return SystemArchives.Open( call.ReadUInt64() ) is { } archive ? Open( call, new StorageService( console.Reader, archive ) ) : FileResult.NoData;
			case 60:
			case 61:
				return Open( call, new SaveDataList() );
			case 1004:
				_logMode = call.ReadUInt32();
				return 0;
			case 1005:
				return Reply( call, _logMode );
			case 1007:
				call.Write( 0u );
				return Reply( call, 1u );
			default:
				return Unsupported( call );
		}
	}

	private uint OpenSaveData( IpcCall call )
	{
		call.ReadUInt64();
		ulong program = call.ReadUInt64();
		call.ReadUInt64();
		call.ReadUInt64();
		call.ReadUInt64();
		SaveKind kind = (SaveKind)call.ReadByte();
		call.ReadByte();
		return console.SaveData.TryOpen( program, kind, call.ReadUInt16(), out FileStore store ) ? Open( call, new FileSystemService( store ) ) : FileResult.NoData;
	}
}

public sealed class SaveDataList : Service
{
	public override uint Handle( IpcCall call ) => call.Command switch
	{
		0 => Reply( call, 0ul ),
		_ => Unsupported( call ),
	};
}

public sealed class FileSystemService( FileStore store ) : Service
{
	private const ulong TotalSpace = 32UL << 30;
	private const int TimestampSize = 32;
	private const uint AllowsWrite = 2 | 4;

	public override uint Handle( IpcCall call )
	{
		string path = call.Command is 10 ? "/" : ReadPath( call, 0 );
		if ( path == null )
			return FileResult.InvalidPath;

		switch ( call.Command )
		{
			case 0:
				call.ReadUInt32();
				return store.CreateFile( path, call.ReadInt64() );
			case 1:
				return store.DeleteFile( path );
			case 2:
				return store.CreateDirectory( path );
			case 3:
				return store.DeleteDirectory( path, false );
			case 4:
				return store.DeleteDirectory( path, true );
			case 5:
				return ReadPath( call, 1 ) is { } fileTarget ? store.RenameFile( path, fileTarget ) : FileResult.InvalidPath;
			case 6:
				return ReadPath( call, 1 ) is { } folderTarget ? store.RenameDirectory( path, folderTarget ) : FileResult.InvalidPath;
			case 7:
				bool isFile = store.IsFile( path );
				return isFile || store.IsDirectory( path ) ? Reply( call, isFile ? 1u : 0u ) : FileResult.NotFound;
			case 8:
				if ( !store.IsFile( path ) )
					return FileResult.NotFound;
				uint mode = call.ReadUInt32();
				return Open( call, new FileService( store.Open( path, (mode & AllowsWrite) != 0 ), mode ) );
			case 9:
				if ( !store.IsDirectory( path ) )
					return FileResult.NotFound;
				uint filter = call.ReadUInt32();
				return Open( call, new DirectoryService( store.List( path, (filter & 1) != 0, (filter & 2) != 0 ) ) );
			case 10:
				return 0;
			case 11:
			case 12:
				return Reply( call, TotalSpace );
			case 13:
				return store.CleanDirectory( path );
			case 14:
				if ( !store.IsFile( path ) )
					return FileResult.NotFound;
				call.Write( stackalloc byte[TimestampSize], 8 );
				return 0;
			default:
				return Unsupported( call );
		}
	}

	private static string ReadPath( IpcCall call, int index )
	{
		string path = call.ReadText( call.Pointer( index ) );
		if ( !path.StartsWith( '/' ) || path.Contains( ".." ) || path.Contains( ':' ) || path.Any( char.IsControl ) )
			return null;

		while ( path.Contains( "//" ) )
			path = path.Replace( "//", "/" );
		return path.Length > 1 ? path.TrimEnd( '/' ) : path;
	}
}

public sealed class FileService( IFileContent file, uint mode ) : Service
{
	private const uint AllowsRead = 1;
	private const uint AllowsWrite = 2;
	private const uint AllowsAppend = 4;
	private const uint FlushAfter = 1;
	private const int RangeInfoSize = 0x40;

	public override uint Handle( IpcCall call )
	{
		switch ( call.Command )
		{
			case 0:
				return (mode & AllowsRead) != 0 ? Read( call ) : FileResult.NotReadable;
			case 1:
				return (mode & AllowsWrite) != 0 ? Write( call ) : FileResult.NotWritable;
			case 2:
				file.Flush();
				return 0;
			case 3:
				if ( (mode & AllowsWrite) == 0 )
					return FileResult.NotWritable;
				file.SetLength( call.ReadInt64() );
				return 0;
			case 4:
				call.Write( file.Length );
				return 0;
			case 5:
				call.Write( stackalloc byte[RangeInfoSize], 4 );
				return 0;
			default:
				return Unsupported( call );
		}
	}

	public override void OnClosed() => file.Close();

	private uint Read( IpcCall call )
	{
		call.ReadUInt64();
		long offset = call.ReadInt64();
		if ( offset < 0 || offset > file.Length )
			return FileResult.OutOfRange;

		IpcBuffer buffer = call.Received( 0 );
		return Reply( call, FileTransfer.Read( file, offset, call.Memory, buffer.Address, Math.Min( call.ReadUInt64(), buffer.Size ) ) );
	}

	private uint Write( IpcCall call )
	{
		uint option = call.ReadUInt32();
		call.ReadUInt32();
		long offset = call.ReadInt64();
		IpcBuffer buffer = call.Sent( 0 );
		ulong left = Math.Min( call.ReadUInt64(), buffer.Size );
		if ( offset < 0 || offset + (long)left > file.Length && (mode & AllowsAppend) == 0 )
			return FileResult.OutOfRange;

		ulong done = 0;
		while ( done < left )
		{
			Span<byte> source = call.Memory.Slice( buffer.Address + done, left - done );
			file.Write( offset + (long)done, source );
			done += (ulong)source.Length;
		}

		if ( (option & FlushAfter) != 0 )
			file.Flush();
		return 0;
	}
}

public sealed class DirectoryService( List<FileEntry> entries ) : Service
{
	private const int EntrySize = 0x310;
	private const int NameSize = 0x300;
	private const int TypeOffset = 0x304;
	private const int SizeOffset = 0x308;

	private int _next;

	public override uint Handle( IpcCall call ) => call.Command switch
	{
		0 => Read( call ),
		1 => Reply( call, (ulong)entries.Count ),
		_ => Unsupported( call ),
	};

	private uint Read( IpcCall call )
	{
		IpcBuffer buffer = call.Received( 0 );
		ulong count = 0;
		Span<byte> data = stackalloc byte[EntrySize];
		for ( ; _next < entries.Count && (count + 1) * EntrySize <= buffer.Size; _next++, count++ )
		{
			FileEntry entry = entries[_next];
			data.Clear();
			Encoding.UTF8.TryGetBytes( entry.Name, data[..NameSize], out _ );
			data[TypeOffset] = (byte)(entry.IsFile ? 1 : 0);
			BinaryPrimitives.WriteInt64LittleEndian( data[SizeOffset..], entry.Size );
			call.Memory.Write( buffer.Address + count * EntrySize, data );
		}

		return Reply( call, count );
	}
}
