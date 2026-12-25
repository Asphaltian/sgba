using System.IO.Compression;

namespace Emulotl;

public sealed class StateEncoder
{
	private byte[] _previous = [];

	public (int Length, byte[] Data) Encode( byte[] state )
	{
		byte[] delta = StateDelta.Combine( state, _previous );
		_previous = state;
		return (state.Length, LinkCompression.Deflate( default, delta, CompressionLevel.Fastest ));
	}
}
