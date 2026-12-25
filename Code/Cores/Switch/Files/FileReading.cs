using System.IO;

namespace Emulotl.Switch;

public static class FileReading
{
	public static byte[] Read( IFileContent source, long offset, int size )
	{
		byte[] data = new byte[size];
		if ( source.Read( offset, data ) != size )
			throw new EndOfStreamException();
		return data;
	}

	public static byte[] ReadAll( IFileContent source ) => Read( source, 0, checked((int)source.Length) );
}
