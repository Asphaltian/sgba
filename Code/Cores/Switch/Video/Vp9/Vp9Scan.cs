namespace Emulotl.Switch;

public sealed class Vp9Scan
{
	public readonly short[] Positions;
	public readonly short[] Neighbours;

	public Vp9Scan( short[] positions, int size, bool looksUp, bool looksLeft )
	{
		Positions = positions;
		Neighbours = new short[(positions.Length + 1) * 2];
		for ( int i = 1; i < positions.Length; i++ )
		{
			int position = positions[i];
			int up = position - size;
			int left = position - 1;
			bool hasUp = position >= size;
			bool hasLeft = position % size != 0;
			Neighbours[i * 2] = (short)(hasUp && (looksUp || !hasLeft) ? up : left);
			Neighbours[i * 2 + 1] = (short)(hasLeft && (looksLeft || !hasUp) ? left : up);
		}
	}
}
