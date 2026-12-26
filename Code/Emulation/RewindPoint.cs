using System.IO;

namespace Emulotl;

public sealed class RewindPoint
{
	public MemoryStream Changes { get; } = new();
	public byte[] Picture { get; set; }
}
