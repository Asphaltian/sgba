namespace Emulotl.Switch;

public struct CallLink
{
	public ulong Address;
	public Action<ArmThread, int> Enter;
	public int Entry;
}
