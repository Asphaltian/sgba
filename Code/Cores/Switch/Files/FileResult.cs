namespace Emulotl.Switch;

public static class FileResult
{
	public const uint NotFound = 2 | 1 << 9;
	public const uint AlreadyExists = 2 | 2 << 9;
	public const uint Locked = 2 | 7 << 9;
	public const uint NotEmpty = 2 | 8 << 9;
	public const uint NoData = 2 | 1002 << 9;
	public const uint OutOfRange = 2 | 3005 << 9;
	public const uint InvalidPath = 2 | 6002 << 9;
	public const uint NotReadable = 2 | 6202 << 9;
	public const uint NotWritable = 2 | 6203 << 9;
}
