namespace Emulotl.Switch;

public static class FileTransfer
{
	public static ulong Read( IFileContent file, long offset, GuestMemory memory, ulong address, ulong size )
	{
		size = Math.Min( size, (ulong)(file.Length - offset) );
		ulong done = 0;
		while ( done < size )
		{
			int count = file.Read( offset + (long)done, memory.SliceForWriting( address + done, size - done ) );
			if ( count == 0 )
				break;
			done += (ulong)count;
		}

		return done;
	}
}
