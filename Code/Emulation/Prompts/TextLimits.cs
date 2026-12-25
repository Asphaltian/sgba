namespace Emulotl;

[Flags]
public enum TextLimits
{
	None = 0,
	NoSpaces = 1 << 1,
	NoAt = 1 << 2,
	NoPercent = 1 << 3,
	NoSlash = 1 << 4,
	NoBackslash = 1 << 5,
	NoDigits = 1 << 6,
	DownloadCode = 1 << 7,
	UserName = 1 << 8,
}
