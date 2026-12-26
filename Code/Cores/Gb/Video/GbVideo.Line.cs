namespace Emulotl.Gb;

public sealed partial class GbVideo
{
	private const int ObjectMargin = 8;

	private readonly ushort[] _lineObjects = new ushort[Width + ObjectMargin * 2];

	private void DrawLine()
	{
		Array.Clear( _lineObjects );
		if ( Has( Lcdc.Objects ) )
			DrawLineObjects();

		if ( !gb.IsColorMode && !Has( Lcdc.Background ) )
			DrawBlankBackground();
		else
			DrawLineBackground();
	}

	private void DrawBlankBackground()
	{
		Span<ushort> output = Screen.Pixels.AsSpan( _line * Width, Width );
		for ( int x = 0; x < output.Length; x++ )
			output[x] = Mix( 0, _lineObjects[x + ObjectMargin] );
	}

	private void DrawLineBackground()
	{
		Span<ushort> output = Screen.Pixels.AsSpan( _line * Width, Width );
		bool canReachWindow = _isWindowLineReached && Has( Lcdc.Window );
		int map = Has( Lcdc.BackgroundMap ) ? SecondMap : FirstMap;
		int column = gb.Io[Register.SCX] / 8;
		int skipped = FineScroll;
		byte row = (byte)(_line + gb.Io[Register.SCY]);
		for ( int x = 0; x < Width; )
		{
			if ( x >= Width - 8 )
				_fetchStep = (FetchStep)(Width - x & 7);

			(byte low, byte high, int attributes) = ReadTile( map, column++, row );
			for ( int bit = skipped; bit < 8 && x < Width; bit++ )
			{
				if ( canReachWindow && WindowColumn == x + 7 )
				{
					canReachWindow = false;
					map = Has( Lcdc.WindowMap ) ? SecondMap : FirstMap;
					column = 0;
					row = ++_windowLine;
					break;
				}

				int flip = (attributes & TileFlags.FlipX) != 0 ? 0 : 7;
				int pixel = PixelQueue.Pack( PixelQueue.ColorOf( low, high, bit ^ flip ), attributes & TileFlags.Palette, (attributes & TileFlags.Priority) != 0, 0 );
				output[x] = Mix( pixel, _lineObjects[x + ObjectMargin] );
				x++;
			}

			skipped = 0;
		}

		(_tileLow, _tileHigh, _) = ReadTile( map, column, row );
	}

	private (byte Low, byte High, int Attributes) ReadTile( int map, int column, byte row )
	{
		int address = map + column % MapWidth + row / 8 * MapWidth;
		byte attributes = gb.IsColor ? Vram[address + BankSize] : (byte)0;
		int data = TileDataAddress( Vram[address], attributes, row );
		return (Vram[data], Vram[data + 1], attributes);
	}

	private void DrawLineObjects()
	{
		while ( _objectCount > 0 )
		{
			int index = _objectIndex[--_objectCount];
			int entry = index * ObjectSize;
			byte flags = Oam[entry + 3];
			int address = ObjectDataAddress( Oam[entry], Oam[entry + 2], flags );
			byte high = Vram[address + 1];
			if ( _objectCount == 0 )
				_glitchData = high;

			int left = Oam[entry + 1];
			if ( left >= Width + ObjectMargin )
				continue;

			int flip = (flags & TileFlags.FlipX) != 0 ? 0 : 7;
			int shared = PixelQueue.Pack( 0, ObjectPalette( flags ), (flags & TileFlags.Priority) != 0, _isPriorityByColumn ? 0 : index );
			for ( int i = 0; i < 8; i++ )
			{
				int pixel = shared | PixelQueue.ColorOf( Vram[address], high, i ^ flip );
				if ( PixelQueue.Covers( pixel, _lineObjects[left + i] ) )
					_lineObjects[left + i] = (ushort)pixel;
			}
		}
	}
}
