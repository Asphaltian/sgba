using System.Buffers.Binary;

namespace Emulotl.Switch;

public struct AdpcmState
{
	public const int Size = 6;

	private const int NibblesPerFrame = 16;
	private const int SamplesPerFrame = NibblesPerFrame - HeaderNibbles;
	private const int HeaderNibbles = 2;
	private const int Precision = 11;

	private byte _header;
	private short _last;
	private short _previous;

	public static AdpcmState Read( ReadOnlySpan<byte> data ) => new()
	{
		_header = data[0],
		_last = BinaryPrimitives.ReadInt16LittleEndian( data[2..] ),
		_previous = BinaryPrimitives.ReadInt16LittleEndian( data[4..] ),
	};

	public static int FindByte( int sample ) => FindNibble( sample ) / 2;

	public static ulong DataSize( int samples ) => (ulong)(FindNibble( samples ) + 1) / 2;

	private static int FindNibble( int sample )
	{
		int rest = sample % SamplesPerFrame;
		return sample / SamplesPerFrame * NibblesPerFrame + (rest == 0 ? 0 : rest + HeaderNibbles);
	}

	public void Decode( Span<float> target, ReadOnlySpan<byte> data, int start, ReadOnlySpan<short> coefficients )
	{
		int nibble = FindNibble( start );
		int origin = nibble / 2;
		for ( int i = 0; i < target.Length; i++, nibble++ )
		{
			if ( nibble % NibblesPerFrame == 0 )
			{
				_header = data[nibble / 2 - origin];
				nibble += HeaderNibbles;
			}

			int packed = data[nibble / 2 - origin];
			int value = (nibble & 1) == 0 ? (sbyte)packed >> 4 : (sbyte)(packed << 4) >> 4;
			int pair = (_header >> 4 & 7) * 2;
			int prediction = coefficients[pair] * _last + coefficients[pair + 1] * _previous;
			int sample = (value << (_header & 15) + Precision) + prediction + (1 << Precision - 1) >> Precision;
			_previous = _last;
			_last = (short)Math.Clamp( sample, short.MinValue, short.MaxValue );
			target[i] = _last;
		}
	}
}
