namespace Emulotl;

public interface INetMode
{
	void OnPeerJoined( Connection conn );
	void OnPeerLeft( int slot, Connection conn );
	void OnBecameHost();
	void OnHostChanged();
	void OnGameStarted();
	void OnPacket( int senderSlot, byte[] payload );
	void Tick();
}
