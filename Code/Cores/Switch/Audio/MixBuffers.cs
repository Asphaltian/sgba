namespace Emulotl.Switch;

public readonly struct MixBuffers( float[][] buffers, int first )
{
	public float[] this[int index] => buffers[Math.Min( first + index, buffers.Length - 1 )];
}
