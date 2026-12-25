using System.IO.Compression;

namespace Emulotl;

public sealed class ScreenEncoder
{
	private const int RepeatFrames = 8;
	private const int RefreshFrames = 60;

	private readonly ScreenSpec[] _screens;
	private readonly byte[][] _previous;
	private readonly int[] _unchangedFrames;
	private readonly byte[] _mask;
	private readonly byte[] _rows;
	private int _frame;

	public ScreenEncoder( ScreenSpec[] screens )
	{
		_screens = screens;
		_previous = [.. screens.Select( screen => new byte[screen.Width * screen.Height * ScreenCodec.SourceBytesPerPixel] )];
		_unchangedFrames = new int[ScreenCodec.CountBlocks( screens )];
		_mask = new byte[ScreenCodec.MaskLength( _unchangedFrames.Length )];
		_rows = new byte[ScreenCodec.CountPixels( screens ) * ScreenCodec.StreamBytesPerPixel];
	}

	public byte[] Encode( byte[][] screens )
	{
		Array.Clear( _mask );
		int length = 0;
		int block = 0;

		for ( int i = 0; i < screens.Length; i++ )
		{
			int blockSize = _screens[i].Width * ScreenCodec.BlockRows * ScreenCodec.SourceBytesPerPixel;
			for ( int offset = 0; offset < screens[i].Length; offset += blockSize, block++ )
			{
				ReadOnlySpan<byte> pixels = screens[i].AsSpan( offset, blockSize );
				bool changed = !pixels.SequenceEqual( _previous[i].AsSpan( offset, blockSize ) );
				_unchangedFrames[block] = changed ? 0 : _unchangedFrames[block] + 1;
				if ( _unchangedFrames[block] >= RepeatFrames && (_frame + block) % RefreshFrames != 0 )
					continue;

				_mask[block >> 3] |= (byte)(1 << (block & 7));
				length = AppendPixels( pixels, length );
			}

			_previous[i] = screens[i];
		}

		_frame++;
		return LinkCompression.Deflate( _mask, _rows.AsSpan( 0, length ), CompressionLevel.Optimal );
	}

	public void Restart() => Array.Clear( _unchangedFrames );

	private int AppendPixels( ReadOnlySpan<byte> pixels, int length )
	{
		for ( int i = 0; i < pixels.Length; i += ScreenCodec.SourceBytesPerPixel )
		{
			_rows[length] = pixels[i];
			_rows[length + 1] = pixels[i + 1];
			_rows[length + 2] = pixels[i + 2];
			length += ScreenCodec.StreamBytesPerPixel;
		}

		return length;
	}
}
