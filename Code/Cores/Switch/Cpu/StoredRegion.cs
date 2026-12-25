namespace Emulotl.Switch;

public sealed class StoredRegion
{
	public ulong[] Starts;
	public bool IsHot;
	public int Age;
	public int Weight;
	public bool IsTaken;
	public Region Region;

	private int Samples => Region?.Samples ?? 0;

	public int CurrentAge => Samples > 0 ? 0 : Age;

	public int CurrentWeight => Samples == 0 ? Weight : Weight == 0 ? Samples : (Weight + Samples) / 2;
}
