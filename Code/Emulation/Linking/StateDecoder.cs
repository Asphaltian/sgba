namespace Emulotl;

public sealed class StateDecoder
{
	private const int MaxStateSize = 64 * 1024 * 1024;

	private byte[] _state = [];

	public byte[] State => _state.Length > 0 ? _state : null;

	public void Decode( int length, byte[] data )
	{
		if ( length is <= 0 or > MaxStateSize )
			return;

		_state = StateDelta.Combine( LinkCompression.Inflate( data, 0, length ), _state );
	}
}
