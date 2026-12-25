namespace Emulotl;

public sealed class ScreenDecoder
{
	private readonly ScreenSpec[] _screens;
	private readonly byte[][] _pixels;
	private readonly int _blockCount;
	private long _latestFrame = -1;

	public bool HasNewFrame { get; private set; }

	public ScreenDecoder( ScreenSpec[] screens )
	{
		_screens = screens;
		_pixels = [.. screens.Select( screen => new byte[screen.Width * screen.Height * ScreenCodec.SourceBytesPerPixel] )];
		_blockCount = ScreenCodec.CountBlocks( screens );
	}

	public ReadOnlySpan<byte> TakeScreen( int screen )
	{
		HasNewFrame = false;
		return _pixels[screen];
	}

	public void Decode( long frame, byte[] data )
	{
		int maskLength = ScreenCodec.MaskLength( _blockCount );
		if ( frame <= _latestFrame || data.Length < maskLength )
			return;

		byte[] rows = LinkCompression.Inflate( data, maskLength, CountRowBytes( data.AsSpan( 0, maskLength ) ) );
		int source = 0;
		int block = 0;
		for ( int i = 0; i < _screens.Length; i++ )
		{
			int blockSize = _screens[i].Width * ScreenCodec.BlockRows * ScreenCodec.SourceBytesPerPixel;
			for ( int offset = 0; offset < _pixels[i].Length; offset += blockSize, block++ )
			{
				if ( IsSent( data, block ) )
					source = CopyPixels( rows, source, _pixels[i].AsSpan( offset, blockSize ) );
			}
		}

		_latestFrame = frame;
		HasNewFrame = true;
	}

	private int CountRowBytes( ReadOnlySpan<byte> mask )
	{
		int bytes = 0;
		int block = 0;
		foreach ( ScreenSpec screen in _screens )
		{
			for ( int row = 0; row < screen.Height; row += ScreenCodec.BlockRows, block++ )
			{
				if ( IsSent( mask, block ) )
					bytes += screen.Width * ScreenCodec.BlockRows * ScreenCodec.StreamBytesPerPixel;
			}
		}

		return bytes;
	}

	private static bool IsSent( ReadOnlySpan<byte> mask, int block ) => (mask[block >> 3] & (1 << (block & 7))) != 0;

	private static int CopyPixels( byte[] rows, int source, Span<byte> pixels )
	{
		for ( int i = 0; i < pixels.Length; i += ScreenCodec.SourceBytesPerPixel )
		{
			pixels[i] = rows[source];
			pixels[i + 1] = rows[source + 1];
			pixels[i + 2] = rows[source + 2];
			pixels[i + 3] = byte.MaxValue;
			source += ScreenCodec.StreamBytesPerPixel;
		}

		return source;
	}
}
