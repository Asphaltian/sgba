using Sandbox.Network;

namespace Emulotl;

public static class LobbyDataKeys
{
	public const string GameTitle = "rom";
	public const string GameCode = "code";
	public const string GameSha1 = "sha1";
	public const string HostName = "host";
	public const string Mode = "mode";
	public const string PlayerCount = "players";
}

public static class LobbyMetadata
{
	public static string GetGameTitle( this LobbyInformation lobby ) =>
		lobby.Get( LobbyDataKeys.GameTitle, string.Empty );

	public static string GetHostName( this LobbyInformation lobby ) =>
		lobby.Get( LobbyDataKeys.HostName, string.Empty );

	public static string GetPlayerCount( this LobbyInformation lobby ) =>
		$"{lobby.Get( LobbyDataKeys.PlayerCount, "1" )} / {NetworkManager.CapFor( ParseMode( lobby.Get( LobbyDataKeys.Mode, string.Empty ) ) )}";

	private static SessionMode ParseMode( string raw ) =>
		int.TryParse( raw, out int mode ) ? (SessionMode)mode : SessionMode.LinkCable;
}
