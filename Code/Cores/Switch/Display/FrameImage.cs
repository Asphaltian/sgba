using System.Buffers.Binary;

namespace Emulotl.Switch;

public sealed class FrameImage
{
	public const int PixelSize = 4;

	private const int BlockWidth = 64;
	private const int BlockHeight = 8;
	private const int BlockSize = BlockWidth * BlockHeight;
	private const int SectorSize = 16;

	private byte[] _linear = [];
	private byte[] _source = [];

	public byte[] Pixels { get; private set; } = new byte[Display.Width * Display.Height * PixelSize];
	public int Version { get; private set; }

	public byte[] Exchange( byte[] pixels )
	{
		byte[] shown = Pixels;
		Pixels = pixels;
		return shown;
	}

	public void Read( GuestMemory memory, ulong address, GraphicBuffer buffer, in PictureArea area )
	{
		int rows = buffer.Height;
		int size = buffer.Pitch * rows;
		if ( _linear.Length < size )
			_linear = new byte[size];
		if ( buffer.IsBlockLinear )
			ReadBlocks( memory, address, buffer.Pitch, rows, buffer.BlockHeightShift );
		else
			memory.Read( address, _linear.AsSpan( 0, size ) );

		int right = area.IsCropped ? Math.Min( area.Right, buffer.Width ) : buffer.Width;
		int bottom = area.IsCropped ? Math.Min( area.Bottom, rows ) : rows;
		int left = area.IsCropped ? Math.Clamp( area.Left, 0, right - 1 ) : 0;
		int top = area.IsCropped ? Math.Clamp( area.Top, 0, bottom - 1 ) : 0;
		int width = right - left;
		int height = bottom - top;
		bool isScaled = width != Display.Width || height != Display.Height;
		if ( isScaled && _source.Length != width * height * PixelSize )
			_source = new byte[width * height * PixelSize];

		byte[] pixels = isScaled ? _source : Pixels;
		int stride = width * PixelSize;
		for ( int y = 0; y < height; y++ )
		{
			int row = area.IsUpsideDown ? height - 1 - y : y;
			Span<byte> target = pixels.AsSpan( row * stride, stride );
			ReadOnlySpan<byte> source = _linear.AsSpan( (top + y) * buffer.Pitch, buffer.Pitch );
			Convert( source, target, left, buffer.Format );
			if ( area.IsMirrored )
				Mirror( target );
		}

		if ( isScaled )
			Scale( width, height );
		Version++;
	}

	private void ReadBlocks( GuestMemory memory, ulong address, int pitch, int rows, int heightShift )
	{
		int columns = pitch / BlockWidth;
		int blockRows = BlockHeight << heightShift;
		Span<byte> block = stackalloc byte[BlockSize];
		for ( int y = 0; y < rows; y += BlockHeight )
		{
			ulong start = address + (ulong)(y / blockRows * columns * BlockWidth * blockRows + y % blockRows / BlockHeight * BlockSize);
			for ( int column = 0; column < columns; column++ )
			{
				memory.Read( start + (ulong)(column * blockRows * BlockWidth), block );
				for ( int sector = 0; sector < BlockSize / SectorSize; sector++ )
				{
					int row = y + (sector >> 1 & 6 | sector & 1);
					int offset = column * BlockWidth + (sector << 3 & 0x10 | sector << 1 & 0x20);
					if ( row < rows )
						block.Slice( sector * SectorSize, SectorSize ).CopyTo( _linear.AsSpan( row * pitch + offset ) );
				}
			}
		}
	}

	private static void Convert( ReadOnlySpan<byte> source, Span<byte> target, int left, int format )
	{
		switch ( format )
		{
			case 4:
				for ( int i = 0; i < target.Length; i += 4 )
				{
					int color = BinaryPrimitives.ReadUInt16LittleEndian( source[(left * 2 + i / 2)..] );
					target[i] = (byte)((color >> 11) * 255 / 31);
					target[i + 1] = (byte)((color >> 5 & 63) * 255 / 63);
					target[i + 2] = (byte)((color & 31) * 255 / 31);
					target[i + 3] = 255;
				}

				return;
			case 5:
				source = source[(left * 4)..];
				for ( int i = 0; i < target.Length; i += 4 )
				{
					target[i] = source[i + 2];
					target[i + 1] = source[i + 1];
					target[i + 2] = source[i];
					target[i + 3] = 255;
				}

				return;
			case 7:
				for ( int i = 0; i < target.Length; i += 4 )
				{
					int color = BinaryPrimitives.ReadUInt16LittleEndian( source[(left * 2 + i / 2)..] );
					target[i] = (byte)((color & 15) * 17);
					target[i + 1] = (byte)((color >> 4 & 15) * 17);
					target[i + 2] = (byte)((color >> 8 & 15) * 17);
					target[i + 3] = 255;
				}

				return;
			default:
				source.Slice( left * 4, target.Length ).CopyTo( target );
				for ( int i = 3; i < target.Length; i += 4 )
					target[i] = 255;
				return;
		}
	}

	private void Scale( int width, int height )
	{
		const int FractionBits = 8;
		const int One = 1 << FractionBits;
		int stepX = (width << 16) / Display.Width;
		int stepY = (height << 16) / Display.Height;
		int at = 0;
		for ( int y = 0; y < Display.Height; y++ )
		{
			int sourceY = Math.Max( 0, y * stepY + stepY / 2 - 0x8000 );
			int top = sourceY >> 16;
			int below = sourceY >> 8 & One - 1;
			ReadOnlySpan<byte> upper = _source.AsSpan( top * width * PixelSize, width * PixelSize );
			ReadOnlySpan<byte> lower = _source.AsSpan( Math.Min( top + 1, height - 1 ) * width * PixelSize, width * PixelSize );
			for ( int x = 0; x < Display.Width; x++, at += PixelSize )
			{
				int sourceX = Math.Max( 0, x * stepX + stepX / 2 - 0x8000 );
				int left = (sourceX >> 16) * PixelSize;
				int right = Math.Min( left + PixelSize, (width - 1) * PixelSize );
				int beside = sourceX >> 8 & One - 1;
				for ( int channel = 0; channel < PixelSize; channel++ )
				{
					int first = upper[left + channel] * (One - beside) + upper[right + channel] * beside;
					int second = lower[left + channel] * (One - beside) + lower[right + channel] * beside;
					Pixels[at + channel] = (byte)(first * (One - below) + second * below >> FractionBits * 2);
				}
			}
		}
	}

	private static void Mirror( Span<byte> row )
	{
		Span<byte> pixel = stackalloc byte[4];
		for ( int i = 0, j = row.Length - 4; i < j; i += 4, j -= 4 )
		{
			row.Slice( i, 4 ).CopyTo( pixel );
			row.Slice( j, 4 ).CopyTo( row[i..] );
			pixel.CopyTo( row[j..] );
		}
	}
}
