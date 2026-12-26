using Sandbox.Audio;

namespace Emulotl;

public enum ScreenLayout
{
	Vertical,
	SideBySide,
	LargeUpper,
	LargeTouch
}

public static class GamePreferences
{
	public const int MaxVolume = 10;

	[ConVar( "sgba.classicfeel", ConVarFlags.Saved )]
	public static bool ReproduceClassicFeel { get; set; } = true;

	[ConVar( "sgba.smallscreen", ConVarFlags.Saved )]
	public static bool DisplayWithSmallScreen { get; set; }

	[ConVar( "sgba.screenlayout", ConVarFlags.Saved )]
	public static ScreenLayout ScreenLayout { get; set; }

	[ConVar( "sgba.handheld", ConVarFlags.Saved )]
	public static bool PlayHandheld { get; set; }

	[ConVar( "sgba.gamevolume", ConVarFlags.Saved, Min = 0, Max = MaxVolume )]
	public static int GameVolume { get; set; } = MaxVolume;

	[ConVar( "sgba.menuvolume", ConVarFlags.Saved, Min = 0, Max = MaxVolume )]
	public static int MenuVolume { get; set; } = MaxVolume;

	[ConVar( "sgba.vibration", ConVarFlags.Saved )]
	public static bool Vibration { get; set; } = true;

	public static void ApplyMenuVolume() => Mixer.FindMixerByName( "UI" ).Volume = MenuVolume / (float)MaxVolume;
}
