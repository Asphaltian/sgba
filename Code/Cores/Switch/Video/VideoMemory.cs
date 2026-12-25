using System.Buffers.Binary;

namespace Emulotl.Switch;

public sealed class VideoMemory( GpuMemory memory )
{
	private const int HalfRun = BlockLayout.RunLength / 2;
	private const ulong EvenBytes = 0x00FF00FF00FF00FF;
	private const ulong EvenPairs = 0x0000FFFF0000FFFF;

	private byte[] _buffer = [];

	public static ulong GetAddress( uint start ) => (ulong)start << 8;

	public static Span<byte> Reserve( ref byte[] buffer, int size )
	{
		if ( buffer.Length < size )
			buffer = new byte[size];
		return buffer.AsSpan( 0, size );
	}

	public void Read( uint start, BlockLayout layout, in VideoPlane target )
	{
		Span<byte> source = Load( start, layout );
		for ( int y = 0; y < target.Height; y++ )
		{
			Span<byte> line = target.Pixels.AsSpan( y * target.Stride, target.Width );
			for ( int x = 0; x < line.Length; x += BlockLayout.RunLength )
			{
				int count = Math.Min( BlockLayout.RunLength, line.Length - x );
				source.Slice( layout.GetOffset( x, y ), count ).CopyTo( line[x..] );
			}
		}
	}

	public void ReadPairs( uint start, BlockLayout layout, in VideoPlane first, in VideoPlane second )
	{
		Span<byte> source = Load( start, layout );
		for ( int y = 0; y < first.Height; y++ )
		{
			Span<byte> evens = first.Pixels.AsSpan( y * first.Stride, first.Width );
			Span<byte> odds = second.Pixels.AsSpan( y * second.Stride, first.Width );
			for ( int x = 0; x < evens.Length; x++ )
			{
				int offset = layout.GetOffset( x * 2, y );
				evens[x] = source[offset];
				odds[x] = source[offset + 1];
			}
		}
	}

	public void Write( uint start, BlockLayout layout, in VideoPlane source )
	{
		Span<byte> target = Clear( layout );
		for ( int y = 0; y < source.Height; y++ )
		{
			ReadOnlySpan<byte> line = source.Pixels.AsSpan( y * source.Stride, source.Width );
			for ( int x = 0; x < line.Length; x += BlockLayout.RunLength )
			{
				int count = Math.Min( BlockLayout.RunLength, line.Length - x );
				line.Slice( x, count ).CopyTo( target.Slice( layout.GetOffset( x, y ), count ) );
			}
		}

		memory.Write( GetAddress( start ), target );
	}

	public void WritePairs( uint start, BlockLayout layout, in VideoPlane first, in VideoPlane second )
	{
		Span<byte> target = Clear( layout );
		for ( int y = 0; y < first.Height; y++ )
		{
			ReadOnlySpan<byte> evens = first.Pixels.AsSpan( y * first.Stride, first.Width );
			ReadOnlySpan<byte> odds = second.Pixels.AsSpan( y * second.Stride, first.Width );
			int x = 0;
			for ( ; x + HalfRun <= evens.Length; x += HalfRun )
			{
				Span<byte> run = target.Slice( layout.GetOffset( x * 2, y ), BlockLayout.RunLength );
				WriteSpread( run, evens[x..], odds[x..] );
				WriteSpread( run[sizeof( ulong )..], evens[(x + sizeof( uint ))..], odds[(x + sizeof( uint ))..] );
			}

			for ( ; x < evens.Length; x++ )
			{
				int offset = layout.GetOffset( x * 2, y );
				target[offset] = evens[x];
				target[offset + 1] = odds[x];
			}
		}

		memory.Write( GetAddress( start ), target );
	}

	private Span<byte> Load( uint start, BlockLayout layout )
	{
		Span<byte> source = Reserve( ref _buffer, layout.GetSize( 1 ) );
		memory.Read( GetAddress( start ), source );
		return source;
	}

	private Span<byte> Clear( BlockLayout layout )
	{
		Span<byte> target = Reserve( ref _buffer, layout.GetSize( 1 ) );
		target.Clear();
		return target;
	}

	private static void WriteSpread( Span<byte> target, ReadOnlySpan<byte> evens, ReadOnlySpan<byte> odds )
	{
		ulong even = Spread( BinaryPrimitives.ReadUInt32LittleEndian( evens ) );
		ulong odd = Spread( BinaryPrimitives.ReadUInt32LittleEndian( odds ) );
		BinaryPrimitives.WriteUInt64LittleEndian( target, even | odd << 8 );
	}

	private static ulong Spread( ulong bytes )
	{
		bytes = (bytes | bytes << 16) & EvenPairs;
		return (bytes | bytes << 8) & EvenBytes;
	}
}
