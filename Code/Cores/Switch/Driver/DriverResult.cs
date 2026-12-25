namespace Emulotl.Switch;

public static class DriverResult
{
	public const uint Success = 0;
	public const uint NotImplemented = 1;
	public const uint BadParameter = 4;
	public const uint Timeout = 5;
	public const uint BadValue = 11;
	public const uint Busy = 14;
	public const uint FileOperationFailed = 0x30003;
}
