using System.IO;
using System.Threading.Tasks;

namespace Emulotl;

public static class FileWriting
{
	private const int Attempts = 20;
	private const int RetryMilliseconds = 5;

	public static Stream OpenForWriting( this BaseFileSystem files, string path, FileMode mode = FileMode.Create )
	{
		for ( int attempt = 1; ; attempt++ )
		{
			try
			{
				return files.OpenWrite( path, mode );
			}
			catch ( IOException ) when ( attempt < Attempts )
			{
				Task.Delay( RetryMilliseconds ).Wait();
			}
		}
	}

	public static void Save( this BaseFileSystem files, string path, ReadOnlySpan<byte> data )
	{
		using Stream stream = files.OpenForWriting( path );
		stream.Write( data );
	}
}
