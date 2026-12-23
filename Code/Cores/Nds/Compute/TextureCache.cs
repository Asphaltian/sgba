namespace Emulotl.Nds;

public sealed partial class TextureCache
{
	private const int MaxTextureSize = 1024;
	private const int MaxArrayBytes = 8 * 1024 * 1024;
	private const int MaxArrayLayers = 64;

	private readonly record struct TextureSlot( int Texture, int Layer );

	public sealed class Entry
	{
		internal uint LastVariant;
		internal uint TextureStart0, TextureSize0;
		internal uint TextureStart1, TextureSize1;
		internal uint PaletteStart, PaletteSize;
		internal ulong TextureHash0, TextureHash1, PaletteHash;
		internal int SizeClass;

		public int Texture { get; internal set; }
		public int Layer { get; internal set; }
	}

	private readonly GPU GPU;
	private readonly ComputeRenderer Parent;
	private readonly Dictionary<ulong, Entry> _entries = [];
	private readonly List<ulong> _invalidated = [];
	private readonly Stack<TextureSlot>[] _free = new Stack<TextureSlot>[64];
	private readonly uint[] _decoded = new uint[MaxTextureSize * MaxTextureSize];
	private int _textureCount;

	public TextureCache( GPU gpu, ComputeRenderer parent )
	{
		GPU = gpu;
		Parent = parent;
		for ( int i = 0; i < _free.Length; i++ )
			_free[i] = new Stack<TextureSlot>();
	}

	public static int TextureWidth( uint texParam ) => 8 << (int)((texParam >> 20) & 0x7);
	public static int TextureHeight( uint texParam ) => 8 << (int)((texParam >> 23) & 0x7);

	public void Reset()
	{
		foreach ( Stack<TextureSlot> free in _free )
			free.Clear();
		_entries.Clear();
		_textureCount = 0;

		if ( Parent.GpuReady )
			Parent.Commands.Record( RenderOp.ResetTextures );
	}

	public bool Update( out int clearBitmapDirty )
	{
		VRAMBitField textureDirty = GPU.VRAMDirty_Texture.DeriveState( GPU.VRAMMap_Texture, GPU );
		VRAMBitField paletteDirty = GPU.VRAMDirty_TexPal.DeriveState( GPU.VRAMMap_TexPal, GPU );

		bool textureChanged = GPU.MakeVRAMFlat_TextureCoherent( textureDirty );
		bool paletteChanged = GPU.MakeVRAMFlat_TexPalCoherent( paletteDirty );

		clearBitmapDirty = 0;
		if ( !textureChanged && !paletteChanged )
			return false;

		if ( textureDirty.CheckRange( 0x40000 / GPU.VRAMDirtyGranularity, 0x20000 / GPU.VRAMDirtyGranularity ) )
			clearBitmapDirty |= 1 << 0;
		if ( textureDirty.CheckRange( 0x60000 / GPU.VRAMDirtyGranularity, 0x20000 / GPU.VRAMDirtyGranularity ) )
			clearBitmapDirty |= 1 << 1;

		_invalidated.Clear();
		foreach ( (ulong key, Entry entry) in _entries )
		{
			if ( (textureChanged && IsTextureInvalid( entry, textureDirty ))
				|| (paletteChanged && IsInvalid( entry.PaletteStart, entry.PaletteSize, entry.PaletteHash, paletteDirty, GPU.VRAMFlat_TexPal )) )
				_invalidated.Add( key );
		}

		foreach ( ulong key in _invalidated )
		{
			_entries.Remove( key, out Entry entry );
			_free[entry.SizeClass].Push( new TextureSlot( entry.Texture, entry.Layer ) );
		}

		return true;
	}

	private bool IsTextureInvalid( Entry entry, VRAMBitField dirty )
	{
		return IsInvalid( entry.TextureStart0, entry.TextureSize0, entry.TextureHash0, dirty, GPU.VRAMFlat_Texture )
			|| IsInvalid( entry.TextureStart1, entry.TextureSize1, entry.TextureHash1, dirty, GPU.VRAMFlat_Texture );
	}

	private static bool IsInvalid( uint start, uint size, ulong hash, VRAMBitField dirty, byte[] vram )
	{
		if ( size == 0 )
			return false;

		uint startBit = start / GPU.VRAMDirtyGranularity;
		uint bitsCount = ((start + size + GPU.VRAMDirtyGranularity - 1) / GPU.VRAMDirtyGranularity) - startBit;
		uint totalBits = (uint)vram.Length / GPU.VRAMDirtyGranularity;
		uint wrappedBits = startBit + bitsCount > totalBits ? startBit + bitsCount - totalBits : 0;

		if ( !dirty.CheckRange( startBit, bitsCount - wrappedBits ) && !dirty.CheckRange( 0, wrappedBits ) )
			return false;

		return Hash( vram, start, size ) != hash;
	}

	private static ulong Hash( byte[] vram, uint start, uint size )
	{
		ulong hash = 0;
		uint mask = (uint)vram.Length - 1;
		for ( uint offset = 0; offset < size; offset += 8 )
		{
			ulong low = BitConverter.ToUInt32( vram, (int)((start + offset) & mask) );
			ulong high = BitConverter.ToUInt32( vram, (int)((start + offset + 4) & mask) );
			hash = (hash ^ (low | (high << 32))) * 0x9E3779B185EBCA87;
			hash ^= hash >> 32;
		}
		return hash;
	}

	public Entry GetTexture( uint texParam, uint palBase )
	{
		texParam &= ~0xC00F0000;

		uint format = (texParam >> 26) & 0x7;
		ulong key = texParam;
		if ( format != 7 )
		{
			key |= (ulong)palBase << 32;
			if ( format == 5 )
				key &= ~(1UL << 29);
		}

		if ( _entries.TryGetValue( key, out Entry entry ) )
			return entry;

		int width = TextureWidth( texParam );
		int height = TextureHeight( texParam );

		entry = new Entry
		{
			TextureStart0 = (texParam & 0xFFFF) * 8,
			SizeClass = (int)((texParam >> 20) & 0x3F)
		};

		Decode( entry, texParam, format, palBase, width, height );

		entry.TextureHash0 = Hash( GPU.VRAMFlat_Texture, entry.TextureStart0, entry.TextureSize0 );
		entry.TextureHash1 = Hash( GPU.VRAMFlat_Texture, entry.TextureStart1, entry.TextureSize1 );
		entry.PaletteHash = Hash( GPU.VRAMFlat_TexPal, entry.PaletteStart, entry.PaletteSize );

		Store( entry, width, height );
		_entries.Add( key, entry );
		return entry;
	}

	private void Decode( Entry entry, uint texParam, uint format, uint palBase, int width, int height )
	{
		uint addr = entry.TextureStart0;
		uint texels = (uint)(width * height);
		uint palAddr = palBase * 16;

		if ( format == 7 )
		{
			entry.TextureSize0 = texels * 2;
			DecodeBitmap( width, height, addr );
			return;
		}

		if ( format == 5 )
		{
			uint slot1addr = 0x20000 + ((addr & 0x1FFFC) >> 1);
			if ( addr >= 0x40000 )
				slot1addr += 0x10000;

			entry.TextureSize0 = texels / 16 * 4;
			entry.TextureStart1 = slot1addr;
			entry.TextureSize1 = texels / 16 * 2;
			entry.PaletteStart = palAddr;
			entry.PaletteSize = 0x10000;
			DecodeCompressed( width, height, addr, slot1addr, palAddr );
			return;
		}

		if ( format == 2 )
			palAddr >>= 1;
		palAddr &= 0x1FFFF;
		entry.PaletteStart = palAddr;

		bool color0Transparent = (texParam & (1 << 29)) != 0;
		switch ( format )
		{
			case 1:
				entry.TextureSize0 = texels;
				entry.PaletteSize = 32 * 2;
				DecodeAlphaIndexed( width, height, addr, palAddr, 3, 5 );
				break;
			case 6:
				entry.TextureSize0 = texels;
				entry.PaletteSize = 8 * 2;
				DecodeAlphaIndexed( width, height, addr, palAddr, 5, 3 );
				break;
			case 2:
				entry.TextureSize0 = texels / 4;
				entry.PaletteSize = 4 * 2;
				DecodePaletted( width, height, addr, palAddr, 2, color0Transparent );
				break;
			case 3:
				entry.TextureSize0 = texels / 2;
				entry.PaletteSize = 16 * 2;
				DecodePaletted( width, height, addr, palAddr, 4, color0Transparent );
				break;
			case 4:
				entry.TextureSize0 = texels;
				entry.PaletteSize = 256 * 2;
				DecodePaletted( width, height, addr, palAddr, 8, color0Transparent );
				break;
		}
	}

	private void Store( Entry entry, int width, int height )
	{
		Stack<TextureSlot> free = _free[entry.SizeClass];
		int layers = Math.Min( MaxArrayBytes / (width * height * 4), MaxArrayLayers );
		if ( free.Count == 0 )
		{
			_textureCount++;
			for ( int i = 0; i < layers; i++ )
				free.Push( new TextureSlot( _textureCount, i ) );
		}

		TextureSlot slot = free.Pop();
		entry.Texture = slot.Texture;
		entry.Layer = slot.Layer;

		RenderCommandBuffer commands = Parent.Commands;
		TextureUpload upload = new()
		{
			Texture = slot.Texture,
			Width = width,
			Height = height,
			Layers = layers,
			Layer = slot.Layer,
			Data = commands.Words.Add( _decoded, 0, width * height )
		};
		commands.Record( RenderOp.UploadTexture, index: commands.TextureUploads.Add( upload ) );
	}
}
