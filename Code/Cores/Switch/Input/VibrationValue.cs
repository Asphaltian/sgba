using System.Buffers.Binary;

namespace Emulotl.Switch;

public readonly record struct VibrationValue( float LowAmplitude, float LowFrequency, float HighAmplitude, float HighFrequency )
{
	public const int Size = 16;

	public static VibrationValue Still => new( 0f, 160f, 0f, 320f );

	public static VibrationValue Read( ReadOnlySpan<byte> data ) => new(
		BinaryPrimitives.ReadSingleLittleEndian( data ),
		BinaryPrimitives.ReadSingleLittleEndian( data[4..] ),
		BinaryPrimitives.ReadSingleLittleEndian( data[8..] ),
		BinaryPrimitives.ReadSingleLittleEndian( data[12..] ) );
}
