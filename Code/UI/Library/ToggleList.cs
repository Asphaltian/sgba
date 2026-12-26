namespace Emulotl;

public class ToggleItem( string name )
{
	public string Name { get; } = name;
	public bool IsHeading { get; init; }
	public string Problem { get; init; }
	public bool IsOn { get; set; }
}

public interface IToggleList
{
	IReadOnlyList<ToggleItem> Items { get; }

	void Apply( EmulatorComponent emulator );
}
