using System.Runtime.CompilerServices;

namespace Emulotl.Switch;

public static class Vp9Lanes
{
	public const ulong Ones = 0x0001000100010001;
	public const ulong Bytes = 0x00FF00FF00FF00FF;

	private const int SignBit = 15;

	[MethodImpl( MethodImplOptions.AggressiveInlining )]
	public static ulong Clamp( ulong lanes, int bias )
	{
		ulong shifted = lanes + (ulong)((1 << SignBit) - bias) * Ones;
		ulong isPositive = shifted >> SignBit & Ones;
		ulong value = shifted & 0x7FFF * Ones & (isPositive << 16) - isPositive;
		ulong isLarge = value + 0x7F00 * Ones >> SignBit & Ones;
		return (value | (isLarge << 8) - isLarge) & Bytes;
	}

	[MethodImpl( MethodImplOptions.AggressiveInlining )]
	public static ulong Average( ulong first, ulong second )
		=> (first | second) - ((first ^ second) >> 1 & 0x7F7F7F7F7F7F7F7F);
}
