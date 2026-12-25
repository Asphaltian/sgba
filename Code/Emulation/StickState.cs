namespace Emulotl;

public readonly record struct StickState( float X, float Y )
{
	private const float Range = short.MaxValue;

	public static long Pack( StickState left, StickState right ) =>
		(long)Pack( left ) << 32 | Pack( right );

	public static StickState UnpackLeft( long state ) => Unpack( (uint)(state >> 32) );

	public static StickState UnpackRight( long state ) => Unpack( (uint)state );

	private static uint Pack( StickState stick ) =>
		(uint)(ushort)(short)(Math.Clamp( stick.X, -1f, 1f ) * Range) << 16 | (ushort)(short)(Math.Clamp( stick.Y, -1f, 1f ) * Range);

	private static StickState Unpack( uint state ) => new( (short)(state >> 16) / Range, (short)state / Range );
}
