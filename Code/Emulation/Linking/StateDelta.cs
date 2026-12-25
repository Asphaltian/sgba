namespace Emulotl;

internal static class StateDelta
{
	public static byte[] Combine( byte[] state, byte[] previous )
	{
		byte[] result = [.. state];
		int shared = Math.Min( state.Length, previous.Length ) & ~7;
		for ( int i = 0; i < shared; i += 8 )
			BitConverter.TryWriteBytes( result.AsSpan( i, 8 ), BitConverter.ToUInt64( state, i ) ^ BitConverter.ToUInt64( previous, i ) );
		return result;
	}
}
