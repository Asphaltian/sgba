namespace Emulotl.Switch;

public sealed class KernelTimer( Action elapsed )
{
	public int Version { get; private set; }

	public void Fire() => elapsed();

	public void Cancel() => Version++;
}
