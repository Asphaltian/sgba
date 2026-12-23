using GbaCore = Emulotl.Gba.Gba;
using Emulotl.Gba;

namespace Emulotl;

public sealed class WirelessAdapterMode : INetMode
{
	private readonly NetworkManager _net;
	private GbaWirelessAdapter _wired;

	public WirelessAdapterMode( NetworkManager net )
	{
		_net = net;
	}

	private GbaWirelessAdapter Adapter => (_net.Emulator?.Core as GbaCore)?.Io?.WirelessAdapter;

	public void OnPeerJoined( Connection conn ) { }

	public void OnPeerLeft( int slot, Connection conn )
	{
		if ( slot >= 0 )
			Adapter?.EnqueueDisconnect( slot );
	}

	public void OnBecameHost() => DisconnectAll();

	public void OnHostChanged() => DisconnectAll();

	public void OnGameStarted() { }

	public void OnPacket( int senderSlot, byte[] payload )
	{
		Adapter?.EnqueueReceive( senderSlot, payload, payload.Length );
	}

	public void Tick()
	{
		GbaWirelessAdapter adapter = Adapter;
		if ( adapter is null || ReferenceEquals( adapter, _wired ) )
			return;

		adapter.Network = _net;
		_wired = adapter;
	}

	private void DisconnectAll()
	{
		GbaWirelessAdapter adapter = Adapter;
		if ( adapter is null )
			return;

		for ( int slot = 0; slot < _net.Roster.SlotCount; slot++ )
			adapter.EnqueueDisconnect( slot );
	}
}
