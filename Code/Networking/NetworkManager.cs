using Emulotl.Gba;
using System.Collections.Concurrent;
using System.Threading.Tasks;
using Sandbox.Network;

namespace Emulotl;

public sealed class NetworkManager : Component, IWirelessNetwork, Component.INetworkListener
{
	public const int MaxWirelessPlayers = 5;
	public const int MaxLinkPlayers = 4;

	private const int BroadcastClientId = 0xFFFF;

	public static NetworkManager Current { get; private set; }

	public SessionState State { get; private set; } = SessionState.Solo;
	public SessionMode Mode { get; private set; } = SessionMode.LinkCable;
	public string GameTitle { get; private set; }
	public string GameSha1 { get; private set; }
	public string GameCode { get; private set; }

	public int PlayerCap => CapFor( Mode );
	public IReadOnlyList<SessionPlayer> Players => _roster.Players;
	public SessionPlayer LocalPlayer => _roster.LocalPlayer;

	public bool IsActive => State != SessionState.Solo;
	public bool IsHost => Networking.IsHost && IsActive;
	public bool IsClient => IsActive && !Networking.IsHost;

	public LinkCableMode Link { get; private set; }

	internal SessionRoster Roster => _roster;
	internal EmulatorComponent Emulator => EmulatorComponent.Current;

	private readonly SessionRoster _roster = new( MaxWirelessPlayers );
	private readonly ConcurrentQueue<(int Slot, byte[] Payload)> _outbox = new();
	private WirelessAdapterMode _wireless;
	private GameEntry _publishedRom;
	private bool _joinedGameRequested;
	private bool _hostChanged;

	private INetMode ActiveMode => Mode == SessionMode.LinkCable ? Link : _wireless;

	protected override void OnAwake()
	{
		Current = this;
		Link = new LinkCableMode( this );
		_wireless = new WirelessAdapterMode( this );
	}

	protected override void OnUpdate()
	{
		if ( Networking.IsActive && State == SessionState.Solo )
			EnterSession();

		while ( _outbox.TryDequeue( out var packet ) )
			DispatchSend( packet.Slot, packet.Payload );

		if ( _hostChanged )
		{
			_hostChanged = false;
			ActiveMode.OnHostChanged();
		}

		PublishSession();
		ActiveMode.Tick();
	}

	protected override void OnDestroy()
	{
		if ( Current == this )
			Current = null;
	}

	private static int CapFor( SessionMode mode ) => mode == SessionMode.LinkCable ? MaxLinkPlayers : MaxWirelessPlayers;

	private void EnterSession()
	{
		if ( Networking.IsHost )
		{
			State = SessionState.Hosting;
			CommitRoster();
			return;
		}

		State = SessionState.Joined;
		ApplySession(
			Networking.GetData( LobbyDataKeys.GameTitle ),
			Networking.GetData( LobbyDataKeys.GameSha1 ),
			Networking.GetData( LobbyDataKeys.GameCode ),
			LobbyMetadata.ParseMode( Networking.GetData( LobbyDataKeys.Mode ) ) );
	}

	public void Host( GameEntry rom, SessionVisibility visibility )
	{
		if ( IsActive || rom is null )
			return;

		Networking.CreateLobby( new LobbyConfig
		{
			MaxPlayers = CapFor( GameLibrary.DetectMode( rom.GameCode ) ),
			Name = rom.DisplayTitle,
			Privacy = ToLobbyPrivacy( visibility ),
			Hidden = visibility == SessionVisibility.InviteOnly,
			DestroyWhenHostLeaves = false
		} );
	}

	public void Leave()
	{
		if ( !IsActive )
			return;

		Link.Exit();
		Networking.Disconnect();

		_roster.Clear();
		State = SessionState.Solo;
		GameTitle = null;
		GameSha1 = null;
		GameCode = null;
		_publishedRom = null;
		_joinedGameRequested = false;
		_hostChanged = false;
	}

	private void PublishSession()
	{
		if ( !IsHost )
			return;

		GameEntry rom = Emulator?.Rom;
		if ( rom is null || rom == _publishedRom )
			return;

		_publishedRom = rom;
		GameTitle = rom.DisplayTitle;
		GameCode = rom.GameCode;
		GameSha1 = null;
		Mode = GameLibrary.DetectMode( rom.GameCode );
		CommitRoster();
		_ = PublishSessionAsync( rom );
	}

	private async Task PublishSessionAsync( GameEntry rom )
	{
		GameHashes hashes = await GameHasher.ComputeAsync( rom );
		if ( !this.IsValid() || !IsHost || rom != _publishedRom || hashes is null )
			return;

		GameSha1 = hashes.Sha1;
		Networking.SetData( LobbyDataKeys.GameTitle, GameTitle );
		Networking.SetData( LobbyDataKeys.GameCode, GameCode );
		Networking.SetData( LobbyDataKeys.GameSha1, GameSha1 );
		Networking.SetData( LobbyDataKeys.Mode, ((int)Mode).ToString() );
		Networking.SetData( LobbyDataKeys.HostName, Connection.Local.DisplayName );
		RpcSyncSession( GameTitle, GameSha1, GameCode, (int)Mode );
	}

	bool INetworkListener.AcceptConnection( Connection channel, ref string reason )
	{
		if ( channel == Connection.Local )
			return true;

		if ( Emulator?.Profile is { HasLinkPort: false } )
		{
			reason = Game.Language.GetPhrase( "error.no_netplay" );
			return false;
		}

		if ( _roster.PlayerCount >= PlayerCap )
		{
			reason = Game.Language.GetPhrase( "error.session_full" );
			return false;
		}

		return true;
	}

	void INetworkListener.OnActive( Connection connection )
	{
		if ( !Networking.IsHost )
			return;

		_roster.AssignSlot( connection, PlayerCap );

		if ( connection != Connection.Local && GameSha1 is not null )
		{
			using ( Rpc.FilterInclude( connection ) )
				RpcSyncSession( GameTitle, GameSha1, GameCode, (int)Mode );
		}

		CommitRoster();
		ActiveMode.OnPeerJoined( connection );
	}

	void INetworkListener.OnDisconnected( Connection connection )
	{
		if ( !Networking.IsHost || connection is null )
			return;

		int slot = _roster.TryGetSlot( connection.Id, out int assigned ) ? assigned : -1;

		_roster.ReleaseSlot( connection );
		CommitRoster();
		ActiveMode.OnPeerLeft( slot, connection );
	}

	void INetworkListener.OnBecameHost( Connection previousHost )
	{
		State = SessionState.Hosting;
		_publishedRom = null;

		ActiveMode.OnBecameHost();

		_roster.Clear();
		_roster.AssignSlot( Connection.Local, PlayerCap );
		if ( Mode == SessionMode.WirelessAdapter )
		{
			foreach ( Connection connection in Connection.All )
			{
				if ( connection != previousHost )
					_roster.AssignSlot( connection, PlayerCap );
			}
		}

		CommitRoster();
	}

	void INetworkListener.OnHostChanged( Connection previousHost, Connection newHost )
	{
		_hostChanged = true;
	}

	internal void SetState( SessionState state ) => State = state;

	internal void CommitRoster()
	{
		if ( !Networking.IsHost )
			return;

		_roster.EnsureLocal( PlayerCap );
		_roster.RebuildLocalView();
		RpcSyncRoster( _roster.Serialize() );
	}

	[Rpc.Broadcast( NetFlags.Reliable | NetFlags.SendImmediate )]
	private void RpcSyncRoster( byte[] payload )
	{
		if ( Networking.IsHost || payload is null || payload.Length < 4 )
			return;

		_roster.Apply( payload );
	}

	[Rpc.Broadcast( NetFlags.Reliable | NetFlags.SendImmediate )]
	private void RpcSyncSession( string gameTitle, string gameSha1, string gameCode, int mode )
	{
		if ( Networking.IsHost )
			return;

		if ( State == SessionState.Solo )
			State = SessionState.Joined;

		ApplySession( gameTitle, gameSha1, gameCode, (SessionMode)mode );
	}

	private void ApplySession( string gameTitle, string gameSha1, string gameCode, SessionMode mode )
	{
		if ( string.IsNullOrEmpty( gameSha1 ) )
			return;

		GameTitle = gameTitle;
		GameSha1 = gameSha1;
		GameCode = gameCode;
		Mode = mode;

		if ( _joinedGameRequested )
			return;

		_joinedGameRequested = true;
		_ = LoadJoinedGameAsync();
	}

	private async Task LoadJoinedGameAsync()
	{
		GameEntry match = await GameLibrary.FindMatchAsync( GameSha1, GameCode );
		if ( !this.IsValid() || !IsClient )
			return;

		EmulatorComponent emulator = Emulator;
		if ( !emulator.IsValid() )
			return;

		if ( match is null )
		{
			Log.Warning( $"[Emulotl] No match in the library for '{GameTitle}' ({GameCode}, {GameSha1})" );
			Leave();
			emulator.Fail( "#error.missing_rom" );
			return;
		}

		if ( Mode == SessionMode.LinkCable )
			emulator.PrepareLinkedClient( match );
		else
			emulator.Restart( match );
	}

	internal void BeginGame() => RpcBeginGame();

	internal void BeginGame( Connection connection )
	{
		using ( Rpc.FilterInclude( connection ) )
			RpcBeginGame();
	}

	[Rpc.Broadcast( NetFlags.Reliable | NetFlags.SendImmediate )]
	private void RpcBeginGame()
	{
		State = SessionState.InGame;
		ActiveMode.OnGameStarted();
	}

	private static LobbyPrivacy ToLobbyPrivacy( SessionVisibility visibility ) => visibility switch
	{
		SessionVisibility.Public => LobbyPrivacy.Public,
		SessionVisibility.FriendsOnly => LobbyPrivacy.FriendsOnly,
		_ => LobbyPrivacy.Private
	};

	internal void SendRaw( int slot, byte[] data ) => ((IWirelessNetwork)this).Send( slot, data, data.Length );

	void IWirelessNetwork.Send( int clientId, byte[] data, int length )
	{
		if ( data is null || length <= 0 )
			return;

		var payload = new byte[length];
		Buffer.BlockCopy( data, 0, payload, 0, length );
		_outbox.Enqueue( (clientId, payload) );
	}

	private void DispatchSend( int slot, byte[] payload )
	{
		if ( !Networking.IsActive )
			return;

		bool isAv = Mode == SessionMode.LinkCable && payload[0] == (byte)LinkCablePacketType.Av;

		if ( slot == BroadcastClientId )
		{
			SendPacket( payload, isAv );
			return;
		}

		Connection target = _roster.ConnectionForSend( slot );
		if ( target is null || target == Connection.Local )
			return;

		using ( Rpc.FilterInclude( target ) )
			SendPacket( payload, isAv );
	}

	private void SendPacket( byte[] payload, bool isAv )
	{
		if ( isAv )
			RpcReceiveAv( payload );
		else
			RpcReceive( payload );
	}

	[Rpc.Broadcast( NetFlags.Reliable | NetFlags.SendImmediate )]
	private void RpcReceive( byte[] payload )
	{
		HandleReceive( payload );
	}

	[Rpc.Broadcast( NetFlags.UnreliableNoDelay )]
	private void RpcReceiveAv( byte[] payload )
	{
		HandleReceive( payload );
	}

	private void HandleReceive( byte[] payload )
	{
		if ( Rpc.Caller == Connection.Local )
			return;

		if ( payload is null || payload.Length < 12 )
			return;

		if ( !_roster.TryGetSlot( Rpc.Caller.Id, out int senderSlot ) )
			return;

		ActiveMode.OnPacket( senderSlot, payload );
	}
}
