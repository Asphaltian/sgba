namespace Emulotl;

public sealed record GameLaunch( GameEntry Rom, SessionVisibility? Visibility )
{
	private const string GameScene = "scenes/minimal.scene";

	private static GameLaunch _pending;

	public static void Start( GameEntry rom, SessionVisibility? visibility = null )
	{
		if ( rom is null || SceneFade.IsLeaving )
			return;

		_pending = new GameLaunch( rom, visibility );
		GamePlayHistory.MarkPlayed( rom.Path );
		AchievementManager.OnGameLaunched( rom.Path );
		SceneFade.Leave( () => Game.ChangeScene( GameScene ) );
	}

	public static GameLaunch Take()
	{
		GameLaunch launch = _pending;
		_pending = null;
		return launch;
	}
}
