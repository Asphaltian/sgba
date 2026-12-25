namespace Emulotl.Switch;

public static class HeapPlace
{
	private const int LowBits = 12;

	public static Vector2 Split( int place ) => new( place >> LowBits, place & (1 << LowBits) - 1 );

	public static string Join( string name ) => $"uint({name}.x) << {LowBits} | uint({name}.y)";
}
