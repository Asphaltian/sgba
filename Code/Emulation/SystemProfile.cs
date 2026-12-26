namespace Emulotl;

public readonly struct ScreenSpec
{
	public readonly int Width;
	public readonly int Height;

	public ScreenSpec( int width, int height )
	{
		Width = width;
		Height = height;
	}
}

public enum DpadDirection
{
	None,
	Up,
	Down,
	Left,
	Right,
}

public readonly struct InputButton
{
	public readonly string Name;
	public readonly string ActionName;
	public readonly DpadDirection Dpad;

	public InputButton( string name, string actionName, DpadDirection dpad = DpadDirection.None )
	{
		Name = name;
		ActionName = actionName;
		Dpad = dpad;
	}
}

public readonly record struct InputStick( InputAnalog Horizontal, InputAnalog Vertical, string Up, string Down, string Left, string Right );

public sealed class SystemProfile
{
	public required string Id { get; init; }
	public required string DisplayName { get; init; }
	public required string[] RomExtensions { get; init; }
	public required ScreenSpec[] Screens { get; init; }
	public bool HasSmoothScaling { get; init; }
	public required int AudioSampleRate { get; init; }
	public int AudioChannels { get; init; } = 2;
	public required int AudioSamplesPerFrame { get; init; }
	public int MicrophoneSampleRate { get; init; }
	public required double NativeFps { get; init; }
	public required int ClockRate { get; init; }
	public required int CyclesPerFrame { get; init; }
	public int FramesAhead { get; init; } = 1;
	public required InputButton[] Buttons { get; init; }
	public InputStick[] Sticks { get; init; } = [];
	public string[] MenuButtons { get; init; } = ["UI_ZL", "UI_ZR"];
	public bool HasTouchscreen { get; init; }
	public Func<IConsoleLink> CreateLink { get; init; }
	public bool HasLink => CreateLink != null;
	public int StateSlotCount { get; init; }
	public uint StateMagic { get; init; }
	public string LibretroPlatform { get; init; }
	public required Func<byte[], string> ReadGameCode { get; init; }
	public Func<System.IO.Stream, ProgramAssets> ReadAssets { get; init; }
	public required Func<IEmulatorCore> CreateCore { get; init; }
	public required Func<IReadOnlyList<IVideoOutput>> CreatePresenter { get; init; }
}
