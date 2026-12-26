using System.Numerics;

namespace Emulotl.Switch;

public static class SilkMath
{
	public static int MultiplyHalf( int left, int right ) => (int)((long)left * (short)right >> 16);

	public static int Multiply( int left, int right ) => (int)((long)left * right >> 16);

	public static int MultiplyTop( int left, int right ) => (int)((long)left * right >> 32);

	public static int Round( int value, int shift ) => shift == 1 ? (value >> 1) + (value & 1) : (value >> shift - 1) + 1 >> 1;

	public static long Round( long value, int shift ) => shift == 1 ? (value >> 1) + (value & 1) : (value >> shift - 1) + 1 >> 1;

	public static short Clip( int value ) => (short)Math.Clamp( value, short.MinValue, short.MaxValue );

	public static int Clip( long value ) => (int)Math.Clamp( value, int.MinValue, int.MaxValue );

	public static int Invert( int value, int precision )
	{
		int room = BitOperations.LeadingZeroCount( (uint)Math.Abs( value ) ) - 1;
		int normal = value << room;
		int inverse = (int.MaxValue >> 2) / (normal >> 16);
		int error = (1 << 29) - MultiplyHalf( normal, inverse ) << 3;
		return Shift( (inverse << 16) + Multiply( error, inverse ), 61 - room - precision );
	}

	public static int Divide( int left, int right, int precision )
	{
		int leftRoom = BitOperations.LeadingZeroCount( (uint)Math.Abs( left ) ) - 1;
		int rightRoom = BitOperations.LeadingZeroCount( (uint)Math.Abs( right ) ) - 1;
		int leftNormal = left << leftRoom;
		int rightNormal = right << rightRoom;
		int inverse = (int.MaxValue >> 2) / (rightNormal >> 16);
		int result = MultiplyHalf( leftNormal, inverse );
		leftNormal -= MultiplyTop( rightNormal, result ) << 3;
		return Shift( result + MultiplyHalf( leftNormal, inverse ), 29 + leftRoom - rightRoom - precision );
	}

	private static int Shift( int value, int shift )
	{
		if ( shift <= 0 )
			return Clip( (long)value << -shift );
		return shift < 32 ? value >> shift : 0;
	}

	public static int FromLogarithm( int value )
	{
		if ( value < 0 )
			return 0;
		if ( value >= 3967 )
			return int.MaxValue;

		int result = 1 << (value >> 7);
		int fraction = value & 0x7F;
		int curve = fraction + MultiplyHalf( fraction * (128 - fraction), -174 );
		return value < 2048 ? result + (result * curve >> 7) : result + (result >> 7) * curve;
	}
}
