namespace Emulotl.Switch;

public sealed class Presentation
{
	public GpuJob Job { get; }
	public List<(ulong Address, GraphicBuffer Buffer, PictureArea Area)> Pictures { get; } = new();

	public Presentation( Action<Presentation> present )
	{
		Job = new GpuJob( () => present( this ) );
	}
}
