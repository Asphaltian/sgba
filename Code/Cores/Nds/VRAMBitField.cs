namespace Emulotl.Nds;

public sealed class VRAMBitField
{
	public readonly ulong[] Data;

	public VRAMBitField( int size )
	{
		Data = new ulong[(size + 0x3F) >> 6];
	}

	public void Clear() => Array.Clear( Data );

	public void SetRange( uint startBit, uint bitsCount )
	{
		uint startEntry = startBit >> 6;
		uint endEntry = (startBit + bitsCount - 1) >> 6;

		for ( uint i = startEntry; i <= endEntry; i++ )
			Data[i] |= RangeMask( i, startBit, bitsCount );
	}

	public bool CheckRange( uint startBit, uint bitsCount )
	{
		if ( bitsCount == 0 )
			return false;

		uint startEntry = startBit >> 6;
		uint endEntry = (startBit + bitsCount - 1) >> 6;

		for ( uint i = startEntry; i <= endEntry; i++ )
		{
			if ( (Data[i] & RangeMask( i, startBit, bitsCount )) != 0 )
				return true;
		}

		return false;
	}

	public static ulong RangeMask( uint entry, uint startBit, uint bitsCount )
	{
		uint endBit = startBit + bitsCount;
		ulong mask = ulong.MaxValue;

		if ( entry == startBit >> 6 )
			mask &= ulong.MaxValue << (int)(startBit & 0x3F);
		if ( entry == endBit >> 6 )
			mask &= ~(ulong.MaxValue << (int)(endBit & 0x3F));

		return mask;
	}
}
