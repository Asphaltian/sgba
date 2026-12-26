using Emulotl.Gba;
using System.Collections.Concurrent;
using System.IO;
using System.Threading.Tasks;
using Sandbox.Network;

namespace Emulotl;

public sealed class NetworkManager : Component, IWirelessNetwork, Component.INetworkListener
{
	public const int MaxWirelessPlayers = 5;
	public const int MaxLinkedPlayers = 4;
	public const int MaxSpectators = 4;

	private const int BroadcastClientId = 0xFFFF;
	private const int SpectatorClientId = 0xFFFE;
	private const float SpectatorLeaveTimeoutSeconds = 2f;

	public static NetworkManager Current { get; private set; }

	public SessionState State { get; private set; } = SessionState.Solo;
	public SessionMode Mode { get; private set; } = SessionMode.Linked;
	public string GameTitle { get; private set; }
	public string GameSha1 { get; private set; }
	public string GameCode { get; private set; }
	public string SystemId { get; private set; }
	public bool IsOriginalGame { get; private set; }

	public int PlayerCap => CapFor( Mode );
	public IReadOnlyList<SessionPlayer> Players => _roster.Players;
	public SessionPlayer LocalPlayer => _roster.LocalPlayer;
	public IReadOnlyList<SessionPlayer> Spectators => _roster.Spectators;
	public bool IsSpectator => _roster.IsLocalSpectator;
	public bool HasSpectators => IsHost && _roster.Spectators.Count > 0;

	public bool IsActive => State != SessionState.Solo;
	public bool IsHost => Networking.IsHost && IsActive;
	public bool IsClient => IsActive && !Networking.IsHost;

	public LinkedMode Link { get; private set; }

	internal SessionRoster Roster => _roster;
	internal EmulatorComponent Emulator => EmulatorComponent.Current;

	private readonly SessionRoster _roster = new( MaxWirelessPlayers );
	private readonly ConcurrentQueue<(int Slot, byte[] Payload)> _outbox = new();
	private WirelessAdapterMode _wireless;
	private GameEntry _publishedRom;
	private GameEntry _joinedGame;
	private bool _joinedGameRequested;
	private bool _isSeated;
	private bool _isStandInHost;
	private bool _hostChanged;

	private INetMode ActiveMode => Mode == SessionMode.Linked ? Link : _wireless;

	protected override void OnAwake()
	{
		Current = this;
		Link = new LinkedMode( this );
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
			if ( IsSpectator )
				StopSpectating();
			else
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

	public static int CapFor( SessionMode mode ) => mode == SessionMode.Linked ? MaxLinkedPlayers : MaxWirelessPlayers;

	private void EnterSession()
	{
		EmulatorComponent.Current?.StopEnhancements();
		if ( Networking.IsHost )
		{
			State = SessionState.Hosting;
			CommitRoster();
			return;
		}

		State = SessionState.Joined;
	}

	public async Task HostAsync( GameEntry rom, SessionVisibility visibility )
	{
		if ( IsActive || rom is null )
			return;

		SessionMode mode = GameLibrary.DetectMode( rom, await GameLibrary.IsOriginalAsync( rom ) );
		if ( !this.IsValid() || IsActive )
			return;

		Networking.CreateLobby( new LobbyConfig
		{
			MaxPlayers = CapFor( mode ) + MaxSpectators,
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
		SystemId = null;
		IsOriginalGame = false;
		_publishedRom = null;
		_joinedGame = null;
		_joinedGameRequested = false;
		_isSeated = false;
		_isStandInHost = false;
		_hostChanged = false;
	}

	private void StopSpectating()
	{
		Leave();
		Emulator?.Fail( "#error.host_left" );
	}

	public void DismissSpectators()
	{
		if ( !HasSpectators )
			return;

		using ( Rpc.FilterInclude( _roster.SpectatorConnections ) )
			RpcDismissSpectators();
	}

	[Rpc.Broadcast( NetFlags.Reliable | NetFlags.SendImmediate | NetFlags.HostOnly )]
	private void RpcDismissSpectators()
	{
		_hostChanged = true;
	}

	public async Task ReturnToMenuAsync()
	{
		RealTimeUntil timeout = SpectatorLeaveTimeoutSeconds;
		while ( HasSpectators && !timeout )
			await Task.Frame();

		Game.ReturnToMenu();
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
		SystemId = rom.SystemId;
		GameSha1 = null;
		_ = PublishSessionAsync( rom );
	}

	private async Task PublishSessionAsync( GameEntry rom )
	{
		GameHashes hashes = await GameHasher.ComputeAsync( rom );
		bool isOriginal = await GameLibrary.IsOriginalAsync( rom );
		if ( !this.IsValid() || !IsHost || rom != _publishedRom || hashes is null )
			return;

		GameSha1 = hashes.Sha1;
		IsOriginalGame = isOriginal;
		Mode = GameLibrary.DetectMode( rom, isOriginal );
		CommitRoster();
		Networking.SetData( LobbyDataKeys.GameTitle, GameTitle );
		Networking.SetData( LobbyDataKeys.GameCode, GameCode );
		Networking.SetData( LobbyDataKeys.GameSha1, GameSha1 );
		Networking.SetData( LobbyDataKeys.Mode, ((int)Mode).ToString() );
		Networking.SetData( LobbyDataKeys.HostName, Connection.Local.DisplayName );
		RpcSyncSession( GameTitle, GameSha1, GameCode, SystemId, IsOriginalGame, (int)Mode );
	}

	bool INetworkListener.AcceptConnection( Connection channel, ref string reason )
	{
		if ( channel == Connection.Local )
			return true;

		if ( _isStandInHost )
		{
			reason = Game.Language.GetPhrase( "error.host_left" );
			return false;
		}

		if ( Emulator?.Profile is { HasLink: false } )
		{
			reason = Game.Language.GetPhrase( "error.no_netplay" );
			return false;
		}

		if ( _roster.PlayerCount + _roster.Spectators.Count >= PlayerCap + MaxSpectators )
		{
			reason = Game.Language.GetPhrase( "error.session_full" );
			return false;
		}

		return true;
	}

	void INetworkListener.OnActive( Connection connection )
	{
		if ( !Networking.IsHost || connection == Connection.Local || GameSha1 is null )
			return;

		using ( Rpc.FilterInclude( connection ) )
			RpcSyncSession( GameTitle, GameSha1, GameCode, SystemId, IsOriginalGame, (int)Mode );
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
		if ( IsSpectator )
		{
			_isStandInHost = true;
			Emulator?.Fail( "#error.host_left" );
			return;
		}

		State = SessionState.Hosting;
		_publishedRom = null;

		ActiveMode.OnBecameHost();

		HashSet<Guid> spectators = [.. _roster.Spectators.Select( spectator => spectator.Id )];
		_roster.Clear();
		_roster.AssignSlot( Connection.Local, PlayerCap );
		if ( Mode == SessionMode.WirelessAdapter )
		{
			foreach ( Connection connection in Connection.All )
			{
				if ( connection != previousHost && !spectators.Contains( connection.Id ) )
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
		if ( !Networking.IsHost || _isStandInHost )
			return;

		_roster.EnsureLocal( PlayerCap );
		_roster.RebuildLocalView();
		Networking.SetData( LobbyDataKeys.PlayerCount, _roster.PlayerCount.ToString() );
		RpcSyncRoster( _roster.Serialize() );
	}

	[Rpc.Broadcast( NetFlags.Reliable | NetFlags.SendImmediate )]
	private void RpcSyncRoster( byte[] payload )
	{
		if ( Networking.IsHost || payload is null || payload.Length < 4 )
			return;

		_roster.Apply( payload );
		TakeSeat();
	}

	[Rpc.Broadcast( NetFlags.Reliable | NetFlags.SendImmediate )]
	private void RpcSyncSession( string gameTitle, string gameSha1, string gameCode, string systemId, bool isOriginal, int mode )
	{
		if ( Networking.IsHost )
			return;

		if ( State == SessionState.Solo )
			State = SessionState.Joined;

		GameTitle = gameTitle;
		GameSha1 = gameSha1;
		GameCode = gameCode;
		SystemId = systemId;
		IsOriginalGame = isOriginal;
		Mode = (SessionMode)mode;

		if ( _joinedGameRequested )
			return;

		_joinedGameRequested = true;
		_ = LoadJoinedGameAsync();
	}

	private async Task LoadJoinedGameAsync()
	{
		_joinedGame = await GameLibrary.FindMatchAsync( SystemId, GameSha1, GameCode, IsOriginalGame );
		if ( this.IsValid() && IsClient )
			RpcRequestSeat( _joinedGame is not null );
	}

	[Rpc.Host( NetFlags.Reliable | NetFlags.SendImmediate )]
	private void RpcRequestSeat( bool hasGame )
	{
		Connection caller = Rpc.Caller;
		int slot = hasGame ? _roster.AssignSlot( caller, PlayerCap ) : -1;
		if ( slot < 0 && !_roster.AddSpectator( caller, MaxSpectators ) )
		{
			caller.Kick( Game.Language.GetPhrase( "error.session_full" ) );
			return;
		}

		CommitRoster();
		if ( slot >= 0 )
			ActiveMode.OnPeerJoined( caller );
	}

	private void TakeSeat()
	{
		EmulatorComponent emulator = Emulator;
		if ( _isSeated || !emulator.IsValid() )
			return;

		if ( IsSpectator )
			emulator.BeginSpectating( SystemId );
		else if ( LocalPlayer is null )
			return;
		else if ( Mode == SessionMode.Linked )
			emulator.PrepareLinkedClient( _joinedGame );
		else
			emulator.Restart( _joinedGame );

		_isSeated = true;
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

	internal void SendToSpectators( LinkAvPacket packet )
	{
		if ( HasSpectators )
			_outbox.Enqueue( (SpectatorClientId, packet.Serialize()) );
	}

	private void DispatchSend( int slot, byte[] payload )
	{
		if ( !Networking.IsActive )
			return;

		if ( slot == SpectatorClientId )
		{
			using ( Rpc.FilterInclude( _roster.SpectatorConnections ) )
				RpcReceiveSpectatorAv( payload );
			return;
		}

		bool isAv = Mode == SessionMode.Linked && LinkPacket.IsAv( payload );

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

	[Rpc.Broadcast( NetFlags.UnreliableNoDelay | NetFlags.HostOnly )]
	private void RpcReceiveSpectatorAv( byte[] payload )
	{
		if ( !IsSpectator )
			return;

		using var stream = new MemoryStream( payload, false );
		using var reader = new BinaryReader( stream );
		reader.ReadByte();
		Emulator?.OnSpectatorAv( LinkAvPacket.Read( reader ) );
	}

	private void HandleReceive( byte[] payload )
	{
		if ( Rpc.Caller == Connection.Local )
			return;

		if ( payload is null || payload.Length == 0 )
			return;

		if ( !_roster.TryGetSlot( Rpc.Caller.Id, out int senderSlot ) )
			return;

		ActiveMode.OnPacket( senderSlot, payload );
	}
}
