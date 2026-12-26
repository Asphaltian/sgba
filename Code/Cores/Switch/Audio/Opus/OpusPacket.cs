using System.IO;

namespace Emulotl.Switch;

public enum OpusMode
{
	None,
	Silk,
	Hybrid,
	Celt,
}

public sealed class OpusPacket
{
	private const int MaximumFrames = 48;
	private const int MaximumLength = 5760;

	private readonly int[] _sizes = new int[MaximumFrames];

	public OpusMode Mode { get; private set; }
	public int Bandwidth { get; private set; }
	public int Channels { get; private set; }
	public int FrameLength { get; private set; }
	public int Count { get; private set; }
	public int Start { get; private set; }
	public int Length { get; private set; }

	public ReadOnlySpan<int> Sizes => _sizes.AsSpan( 0, Count );

	public static int CountSamples( ReadOnlySpan<byte> data )
	{
		if ( data.IsEmpty )
			return 0;

		int count = (data[0] & 3) switch
		{
			0 => 1,
			3 => data.Length > 1 ? data[1] & 0x3F : 0,
			_ => 2,
		};
		int samples = count * GetFrameLength( data[0] );
		return samples <= MaximumLength ? samples : 0;
	}

	private static int GetFrameLength( int header )
	{
		int size = header >> 3 & 3;
		if ( (header & 0x80) != 0 )
			return 120 << size;
		if ( (header & 0x60) == 0x60 )
			return 480 << (size & 1);
		return size == 3 ? 2880 : 480 << size;
	}

	public void Read( ReadOnlySpan<byte> data, bool isDelimited )
	{
		if ( CountSamples( data ) == 0 )
			throw new InvalidDataException( "The packet has no frames" );

		int header = data[0];
		Mode = (header & 0x80) != 0 ? OpusMode.Celt : (header & 0x60) == 0x60 ? OpusMode.Hybrid : OpusMode.Silk;
		Bandwidth = Mode switch
		{
			OpusMode.Celt => (header >> 5 & 3) is int band and > 0 ? band + 1 : 0,
			OpusMode.Hybrid => 3 + (header >> 4 & 1),
			_ => header >> 5 & 3,
		};
		Channels = (header & 4) != 0 ? 2 : 1;
		FrameLength = GetFrameLength( header );
		Start = 1;

		int padding = 0;
		bool isEven = true;
		switch ( header & 3 )
		{
			case 0:
				Count = 1;
				break;
			case 1:
				Count = 2;
				break;
			case 2:
				Count = 2;
				isEven = false;
				break;
			default:
				int layout = data[Start++];
				Count = layout & 0x3F;
				isEven = (layout & 0x80) == 0;
				if ( (layout & 0x40) != 0 )
					padding = ReadPadding( data );
				break;
		}

		ReadSizes( data, padding, isEven, isDelimited );
	}

	private int ReadPadding( ReadOnlySpan<byte> data )
	{
		int padding = 0;
		int part;
		do
		{
			part = Next( data );
			padding += Math.Min( part, 254 );
		}
		while ( part == 255 );
		return padding;
	}

	private void ReadSizes( ReadOnlySpan<byte> data, int padding, bool isEven, bool isDelimited )
	{
		int last = Count - 1;
		int total = 0;
		if ( !isEven )
		{
			for ( int i = 0; i < last; i++ )
				total += _sizes[i] = ReadSize( data );
		}

		if ( isDelimited )
			_sizes[last] = ReadSize( data );
		else
			_sizes[last] = isEven ? (data.Length - padding - Start) / Count : data.Length - padding - Start - total;

		if ( isEven )
			_sizes.AsSpan( 0, last ).Fill( _sizes[last] );
		total = isEven ? _sizes[last] * Count : total + _sizes[last];

		Length = Start + total + padding;
		bool isExact = isDelimited ? Length <= data.Length : Length == data.Length;
		if ( !isExact || _sizes[last] is < 0 or > OpusReader.MaximumLength )
			throw new InvalidDataException( "The packet has a wrong size" );
	}

	private int ReadSize( ReadOnlySpan<byte> data )
	{
		int size = Next( data );
		return size < 252 ? size : size + 4 * Next( data );
	}

	private int Next( ReadOnlySpan<byte> data )
	{
		if ( Start >= data.Length )
			throw new InvalidDataException( "The packet ended too early" );

		return data[Start++];
	}
}
