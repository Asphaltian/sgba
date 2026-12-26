using System.IO;

namespace Emulotl.Switch;

public static class SwitchSystem
{
	public static SystemProfile Profile { get; } = Build();

	private static ProgramAssets ReadAssets( Stream stream )
		=> GamePackage.OpenFiles( new StreamFile( stream ) ) is { } files ? GameAssets.Read( files ) : NroAssets.Read( stream );

	private static SystemProfile Build() => new()
	{
		Id = "switch",
		DisplayName = "Nintendo Switch",
		RomExtensions = ["nsp", "xci", "nro"],
		Screens = [new ScreenSpec( Display.Width, Display.Height )],
		HasSmoothScaling = true,
		AudioSampleRate = AudioMixer.Rate,
		AudioSamplesPerFrame = AudioMixer.FrameSamples,
		NativeFps = (double)Kernel.CyclesPerSecond / Kernel.CyclesPerFrame,
		ClockRate = (int)Kernel.CyclesPerSecond,
		CyclesPerFrame = (int)Kernel.CyclesPerFrame,
		FramesAhead = 2,
		Buttons =
		[
			new InputButton( "A", "Switch_A" ),
			new InputButton( "B", "Switch_B" ),
			new InputButton( "X", "Switch_X" ),
			new InputButton( "Y", "Switch_Y" ),
			new InputButton( "Left Stick", "Switch_LeftStick" ),
			new InputButton( "Right Stick", "Switch_RightStick" ),
			new InputButton( "L", "Switch_L" ),
			new InputButton( "R", "Switch_R" ),
			new InputButton( "ZL", "Switch_ZL" ),
			new InputButton( "ZR", "Switch_ZR" ),
			new InputButton( "+", "Switch_Plus" ),
			new InputButton( "−", "Switch_Minus" ),
			new InputButton( "Left", "Switch_Left" ),
			new InputButton( "Up", "Switch_Up" ),
			new InputButton( "Right", "Switch_Right" ),
			new InputButton( "Down", "Switch_Down" ),
		],
		MenuButtons = ["UI_L", "UI_R", "UI_ZL", "UI_ZR"],
		Sticks =
		[
			new InputStick( InputAnalog.LeftStickX, InputAnalog.LeftStickY, "Switch_LeftStickUp", "Switch_LeftStickDown", "Switch_LeftStickLeft", "Switch_LeftStickRight" ),
			new InputStick( InputAnalog.RightStickX, InputAnalog.RightStickY, "Switch_RightStickUp", "Switch_RightStickDown", "Switch_RightStickLeft", "Switch_RightStickRight" ),
		],
		HasTouchscreen = true,
		ReadGameCode = _ => null,
		ReadAssets = ReadAssets,
		CreateCore = () => new SwitchCore(),
		CreatePresenter = () => [new SwitchScreen()],
	};
}
