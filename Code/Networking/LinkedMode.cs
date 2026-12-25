using System.IO;
using System.Numerics;

namespace Emulotl;

public sealed class LinkedMode : INetMode
{
	private const int HostSlot = 0;

	private readonly NetworkManager _net;

	private bool _active;
	private int _linkedMask;

	public LinkedMode( NetworkManager net )
	{
		_net = net;
	}

	public void OnPeerJoined( Connection conn ) => ApplyRoster();
	public void OnPeerLeft( int slot, Connection conn ) => ApplyRoster();
	public void OnGameStarted() => BeginLinkedPlay();
	public void Tick() { }

	public void OnBecameHost()
	{
		_active = false;
		_linkedMask = 0;
		_net.Emulator?.ContinueSoloFromLinkedClient();
	}

	public void OnHostChanged()
	{
		EmulatorComponent emu = _net.Emulator;
		if ( emu?.IsLinked == true )
			emu.ResumeSoloAfterHostLost();
		else
			_net.Leave();
	}

	public void Exit()
	{
		_active = false;
		_linkedMask = 0;
		_net.Emulator?.EndLinkedMode();
	}

	public void BeginLinkedPlay()
	{
		var emu = _net.Emulator;
		if ( emu == null )
			return;

		if ( _net.IsHost )
			emu.BeginLinkedHost();
		else if ( _net.IsClient && !_net.IsSpectator )
			emu.BeginLinkedClient();
	}

	private void ApplyRoster()
	{
		if ( !Networking.IsHost )
			return;

		var emu = _net.Emulator;
		if ( emu == null )
			return;

		int mask = _net.Roster.ActiveMask();
		if ( mask == _linkedMask )
			return;

		int count = BitOperations.PopCount( (uint)mask );

		if ( !_active )
		{
			if ( count < 2 )
				return;

			_active = true;
			_linkedMask = mask;
			_net.SetState( SessionState.InGame );
			_net.BeginGame();
			return;
		}

		if ( count < 2 )
		{
			_active = false;
			_linkedMask = 0;
			ReturnToLobby();
			emu.ContinueSoloFromLinkedHost();
			return;
		}

		int additions = mask & ~_linkedMask;
		_linkedMask = mask;
		emu.SyncLinkedHostSlots( _net.Roster.ActiveSlots() );

		for ( int slot = 0; slot < _net.Roster.SlotCount; slot++ )
		{
			if ( (additions & (1 << slot)) == 0 )
				continue;

			var conn = _net.Roster.ConnectionAt( slot );
			if ( conn is not null && conn != Connection.Local )
				_net.BeginGame( conn );
		}
	}

	private void ReturnToLobby()
	{
		_net.Roster.ReleaseRemoteSlots();
		_net.CommitRoster();
		_net.SetState( SessionState.Hosting );
	}

	public void SendInput( int buttons, int touch )
	{
		if ( _net.IsClient )
			_net.SendRaw( HostSlot, new LinkInputPacket( buttons, touch ).Serialize() );
	}

	public void SendSave( byte[] saveData )
	{
		if ( _net.IsClient )
			_net.SendRaw( HostSlot, new LinkSavePacket( saveData ).Serialize() );
	}

	public void SendMicrophone( short[] samples )
	{
		if ( _net.IsClient )
			_net.SendRaw( HostSlot, new LinkMicrophonePacket( true, samples ).Serialize() );
	}

	public void SendMicrophoneState( int slot, bool isOpen )
	{
		if ( _net.IsHost )
			_net.SendRaw( slot, new LinkMicrophonePacket( isOpen, null ).Serialize() );
	}

	public void SendAv( int slot, LinkAvPacket packet )
	{
		if ( _net.IsHost )
			_net.SendRaw( slot, packet.Serialize() );
	}

	public void SendState( int slot, LinkStatePacket packet )
	{
		if ( _net.IsHost )
			_net.SendRaw( slot, packet.Serialize() );
	}

	public void OnPacket( int senderSlot, byte[] payload )
	{
		using var stream = new MemoryStream( payload, false );
		using var reader = new BinaryReader( stream );

		EmulatorComponent emulator = _net.Emulator;
		var type = (LinkPacketType)reader.ReadByte();
		if ( _net.IsHost )
		{
			if ( type == LinkPacketType.Input )
				emulator?.OnRemoteInput( senderSlot, LinkInputPacket.Read( reader ) );
			else if ( type == LinkPacketType.Save )
				emulator?.OnRemoteSave( senderSlot, LinkSavePacket.Read( reader ) );
			else if ( type == LinkPacketType.Microphone )
				emulator?.OnRemoteMicrophone( senderSlot, LinkMicrophonePacket.Read( reader ) );
			return;
		}

		if ( type == LinkPacketType.Av )
			emulator?.OnRemoteAv( LinkAvPacket.Read( reader ) );
		else if ( type == LinkPacketType.State )
			emulator?.OnRemoteState( LinkStatePacket.Read( reader ) );
		else if ( type == LinkPacketType.Microphone )
			emulator?.OnRemoteMicrophone( LinkMicrophonePacket.Read( reader ) );
	}
}
