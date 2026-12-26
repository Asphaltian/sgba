using System.Text;

namespace Emulotl.Gb;

public static class GbSystem
{
	public const uint StateMagic = 0x53424745;

	private const int StateSlots = 4;
	private const int ColorFlagOffset = 0x143;
	private const int ColorFlag = 0x80;
	private const int GameCodeOffset = 0x13F;
	private const int GameCodeLength = 4;

	public static SystemProfile Profile { get; } = Build( "gb", "Game Boy" );
	public static SystemProfile ColorProfile { get; } = Build( "gbc", "Game Boy Color" );

	private static SystemProfile Build( string id, string name ) => new()
	{
		Id = id,
		DisplayName = name,
		RomExtensions = [id],
		Screens = [new ScreenSpec( GbVideo.Width, GbVideo.Height )],
		AudioSampleRate = GbAudio.SampleRate,
		AudioSamplesPerFrame = GbAudio.SamplesPerFrame,
		NativeFps = Gb.ClockRate / (double)Gb.FrameLength,
		ClockRate = Gb.ClockRate,
		CyclesPerFrame = Gb.FrameLength,
		Buttons =
		[
			new InputButton( "Right", "GBA_Right", DpadDirection.Right ),
			new InputButton( "Left", "GBA_Left", DpadDirection.Left ),
			new InputButton( "Up", "GBA_Up", DpadDirection.Up ),
			new InputButton( "Down", "GBA_Down", DpadDirection.Down ),
			new InputButton( "A", "GBA_A" ),
			new InputButton( "B", "GBA_B" ),
			new InputButton( "Select", "GBA_Select" ),
			new InputButton( "Start", "GBA_Start" )
		],
		CreateLink = () => new GbLinkCable(),
		StateSlotCount = StateSlots,
		StateMagic = StateMagic,
		LibretroPlatform = $"Nintendo - {name}",
		ReadGameCode = ReadGameCode,
		CreateCore = () => new Gb( SystemRegistry.ById( id ) ),
		CreatePresenter = () => [GbScreen.CreatePresenter()]
	};

	public static bool IsColorGame( byte[] romData ) => (romData[ColorFlagOffset] & ColorFlag) != 0;

	public static string ReadGameCode( byte[] romData )
	{
		if ( romData?.Length <= ColorFlagOffset || !IsColorGame( romData ) )
			return null;

		string code = Encoding.ASCII.GetString( romData, GameCodeOffset, GameCodeLength );
		return code.All( char.IsAsciiLetterOrDigit ) ? code : null;
	}
}
