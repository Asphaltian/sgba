using System.Buffers.Binary;

namespace Emulotl.Switch;

public static class Bc6Decoder
{
	public const int BlockSize = 16;
	public const int BlockWidth = 4;
	public const int TexelCount = BlockWidth * BlockWidth;

	private const int Channels = 3;
	private const int EndpointValues = 4 * Channels;
	private const int PartitionStart = 77;
	private const int PartitionBits = 5;
	private const ulong Opaque = 0x3C00ul << 48;

	private sealed class Mode
	{
		public readonly int Start;
		public readonly int Width;
		public readonly int[] Deltas;
		public readonly (int Value, int Bit)[] Fields;
		public readonly bool IsPaired;

		public Mode( int start, int width, int[] deltas, string layout )
		{
			Start = start;
			Width = width;
			Deltas = deltas;
			Fields = layout.Split( ' ' ).SelectMany( ReadField ).ToArray();
			IsPaired = layout.Contains( 'z' );
		}
	}

	private static readonly Mode[] Modes = BuildModes();

	private static readonly ushort[] Partitions =
	[
		0xCCCC, 0x8888, 0xEEEE, 0xECC8, 0xC880, 0xFEEC, 0xFEC8, 0xEC80,
		0xC800, 0xFFEC, 0xFE80, 0xE800, 0xFFE8, 0xFF00, 0xFFF0, 0xF000,
		0xF710, 0x008E, 0x7100, 0x08CE, 0x008C, 0x7310, 0x3100, 0x8CCE,
		0x088C, 0x3110, 0x6666, 0x366C, 0x17E8, 0x0FF0, 0x718E, 0x399C,
	];

	private static readonly byte[] Anchors =
	[
		15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15,
		15, 2, 8, 2, 2, 8, 8, 15, 2, 8, 2, 2, 8, 8, 2, 2,
	];

	private static readonly byte[] PairedWeights = [0, 9, 18, 27, 37, 46, 55, 64];
	private static readonly byte[] SingleWeights = [0, 4, 9, 13, 17, 21, 26, 30, 34, 38, 43, 47, 51, 55, 60, 64];

	public static void DecodeSigned( ReadOnlySpan<byte> block, Span<ulong> texels )
	{
		ulong low = BinaryPrimitives.ReadUInt64LittleEndian( block );
		ulong high = BinaryPrimitives.ReadUInt64LittleEndian( block[8..] );
		if ( Modes[(int)(low & 31)] is not { } mode )
		{
			texels[..TexelCount].Fill( Opaque );
			return;
		}

		Span<int> values = stackalloc int[EndpointValues];
		ReadEndpoints( mode, low, high, values );
		int partition = mode.IsPaired ? (int)Take( low, high, PartitionStart, PartitionBits ) : 0;
		int at = mode.IsPaired ? PartitionStart + PartitionBits : mode.Start + mode.Fields.Length;
		int indexBits = mode.IsPaired ? 3 : 4;
		byte[] weights = mode.IsPaired ? PairedWeights : SingleWeights;
		for ( int i = 0; i < TexelCount; i++ )
		{
			int bits = i == 0 || mode.IsPaired && i == Anchors[partition] ? indexBits - 1 : indexBits;
			int weight = weights[(int)Take( low, high, at, bits )];
			int first = mode.IsPaired && (Partitions[partition] >> i & 1) != 0 ? 2 * Channels : 0;
			at += bits;
			ulong texel = Opaque;
			for ( int channel = 0; channel < Channels; channel++ )
			{
				int value = values[first + channel] * (64 - weight) + values[first + Channels + channel] * weight + 32 >> 6;
				texel |= (ulong)ToHalf( value ) << channel * 16;
			}

			texels[i] = texel;
		}
	}

	private static void ReadEndpoints( Mode mode, ulong low, ulong high, Span<int> values )
	{
		values.Clear();
		int at = mode.Start;
		foreach ( (int value, int bit) in mode.Fields )
			values[value] |= (int)Take( low, high, at++, 1 ) << bit;

		for ( int i = 0; i < values.Length; i++ )
		{
			int delta = i < Channels ? 0 : mode.Deltas[i % Channels];
			values[i] = Extend( delta == 0 ? values[i] : values[i % Channels] + Extend( values[i], delta ), mode.Width );
		}

		foreach ( ref int value in values )
			value = Widen( value, mode.Width );
	}

	private static ulong Take( ulong low, ulong high, int position, int count )
	{
		ulong value = position >= 64 ? high >> position - 64 : position == 0 ? low : low >> position | high << 64 - position;
		return value & (1ul << count) - 1;
	}

	private static int Extend( int value, int bits ) => value << 32 - bits >> 32 - bits;

	private static int Widen( int value, int bits )
	{
		int size = Math.Abs( value );
		if ( bits >= 16 || size == 0 )
			return value;

		int result = size >= (1 << bits - 1) - 1 ? 0x7FFF : (size << 15) + 0x4000 >> bits - 1;
		return value < 0 ? -result : result;
	}

	private static uint ToHalf( int value ) => value < 0 ? 0x8000u | (uint)(-value * 31 >> 5) : (uint)(value * 31 >> 5);

	private static Mode[] BuildModes()
	{
		Mode[] result = new Mode[32];
		Mode first = new( 2, 10, [5, 5, 5], "gy4 by4 bz4 rw9:0 gw9:0 bw9:0 rx4:0 gz4 gy3:0 gx4:0 bz0 gz3:0 bx4:0 bz1 by3:0 ry4:0 bz2 rz4:0 bz3" );
		Mode second = new( 2, 7, [6, 6, 6], "gy5 gz4 gz5 rw6:0 bz0 bz1 by4 gw6:0 by5 bz2 gy4 bw6:0 bz3 bz5 bz4 rx5:0 gy3:0 gx5:0 gz3:0 bx5:0 by3:0 ry5:0 rz5:0" );
		for ( int i = 0; i < result.Length; i += 4 )
		{
			result[i] = first;
			result[i + 1] = second;
		}

		result[2] = new Mode( 5, 11, [5, 4, 4], "rw9:0 gw9:0 bw9:0 rx4:0 rw10 gy3:0 gx3:0 gw10 bz0 gz3:0 bx3:0 bw10 bz1 by3:0 ry4:0 bz2 rz4:0 bz3" );
		result[6] = new Mode( 5, 11, [4, 5, 4], "rw9:0 gw9:0 bw9:0 rx3:0 rw10 gz4 gy3:0 gx4:0 gw10 gz3:0 bx3:0 bw10 bz1 by3:0 ry3:0 bz0 bz2 rz3:0 gy4 bz3" );
		result[10] = new Mode( 5, 11, [4, 4, 5], "rw9:0 gw9:0 bw9:0 rx3:0 rw10 by4 gy3:0 gx3:0 gw10 bz0 gz3:0 bx4:0 bw10 by3:0 ry3:0 bz1 bz2 rz3:0 bz4 bz3" );
		result[14] = new Mode( 5, 9, [5, 5, 5], "rw8:0 by4 gw8:0 gy4 bw8:0 bz4 rx4:0 gz4 gy3:0 gx4:0 bz0 gz3:0 bx4:0 bz1 by3:0 ry4:0 bz2 rz4:0 bz3" );
		result[18] = new Mode( 5, 8, [6, 5, 5], "rw7:0 gz4 by4 gw7:0 bz2 gy4 bw7:0 bz3 bz4 rx5:0 gy3:0 gx4:0 bz0 gz3:0 bx4:0 bz1 by3:0 ry5:0 rz5:0" );
		result[22] = new Mode( 5, 8, [5, 6, 5], "rw7:0 bz0 by4 gw7:0 gy5 gy4 bw7:0 gz5 bz4 rx4:0 gz4 gy3:0 gx5:0 gz3:0 bx4:0 bz1 by3:0 ry4:0 bz2 rz4:0 bz3" );
		result[26] = new Mode( 5, 8, [5, 5, 6], "rw7:0 bz1 by4 gw7:0 by5 gy4 bw7:0 bz5 bz4 rx4:0 gz4 gy3:0 gx4:0 bz0 gz3:0 bx5:0 by3:0 ry4:0 bz2 rz4:0 bz3" );
		result[30] = new Mode( 5, 6, [0, 0, 0], "rw5:0 gz4 bz0 bz1 by4 gw5:0 gy5 by5 bz2 gy4 bw5:0 gz5 bz3 bz5 bz4 rx5:0 gy3:0 gx5:0 gz3:0 bx5:0 by3:0 ry5:0 rz5:0" );
		result[3] = new Mode( 5, 10, [0, 0, 0], "rw9:0 gw9:0 bw9:0 rx9:0 gx9:0 bx9:0" );
		result[7] = new Mode( 5, 11, [9, 9, 9], "rw9:0 gw9:0 bw9:0 rx8:0 rw10 gx8:0 gw10 bx8:0 bw10" );
		result[11] = new Mode( 5, 12, [8, 8, 8], "rw9:0 gw9:0 bw9:0 rx7:0 rw10:11 gx7:0 gw10:11 bx7:0 bw10:11" );
		result[15] = new Mode( 5, 16, [4, 4, 4], "rw9:0 gw9:0 bw9:0 rx3:0 rw10:15 gx3:0 gw10:15 bx3:0 bw10:15" );
		return result;
	}

	private static IEnumerable<(int Value, int Bit)> ReadField( string field )
	{
		int value = "wxyz".IndexOf( field[1] ) * Channels + "rgb".IndexOf( field[0] );
		string[] ends = field[2..].Split( ':' );
		int last = int.Parse( ends[0] );
		int first = int.Parse( ends[^1] );
		int step = first <= last ? 1 : -1;
		for ( int bit = first; bit != last + step; bit += step )
			yield return (value, bit);
	}
}
