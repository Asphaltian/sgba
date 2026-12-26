namespace Emulotl.Gb;

public sealed class PixelQueue
{
	public const int Length = 8;
	public const int ColorMask = 3;
	public const int BehindBackground = 0x20;

	private const int PaletteShift = 2;
	private const int PriorityShift = 8;

	private readonly ushort[] _pixels = new ushort[Length];
	private int _start;

	public int Count;

	public static int PaletteOf( int pixel ) => pixel >> PaletteShift & 7;

	public static int Pack( int color, int palette, bool isBehind, int priority )
	{
		return color | palette << PaletteShift | (isBehind ? BehindBackground : 0) | priority << PriorityShift;
	}

	public static bool Covers( int pixel, int other )
	{
		return (pixel & ColorMask) != 0 && ((other & ColorMask) == 0 || other >> PriorityShift > pixel >> PriorityShift);
	}

	public void Clear() => _start = Count = 0;

	public int Pop()
	{
		int pixel = _pixels[_start];
		_start = _start + 1 & Length - 1;
		Count--;
		return pixel;
	}

	public void InsertBlank()
	{
		_start = _start - 1 & Length - 1;
		_pixels[_start] = 0;
		Count = 1;
	}

	public void PushTile( byte low, byte high, int attributes )
	{
		int flip = (attributes & TileFlags.FlipX) != 0 ? 0 : 7;
		int shared = Pack( 0, attributes & TileFlags.Palette, (attributes & TileFlags.Priority) != 0, 0 );
		for ( int i = 0; i < Length; i++ )
			_pixels[i] = (ushort)(shared | ColorOf( low, high, i ^ flip ));
		Count = Length;
	}

	public void OverlayObject( byte low, byte high, int palette, int flags, int priority )
	{
		for ( ; Count < Length; Count++ )
			_pixels[_start + Count & Length - 1] = 0;

		int flip = (flags & TileFlags.FlipX) != 0 ? 0 : 7;
		int shared = Pack( 0, palette, (flags & TileFlags.Priority) != 0, priority );
		for ( int i = 0; i < Length; i++ )
		{
			int slot = _start + i & Length - 1;
			int pixel = shared | ColorOf( low, high, i ^ flip );
			if ( Covers( pixel, _pixels[slot] ) )
				_pixels[slot] = (ushort)pixel;
		}
	}

	public static int ColorOf( byte low, byte high, int bit ) => low >> bit & 1 | (high >> bit & 1) << 1;

	public void DoSavestate( Savestate file )
	{
		file.VarArray( _pixels );
		file.Var( ref _start );
		file.Var( ref Count );
	}
}
