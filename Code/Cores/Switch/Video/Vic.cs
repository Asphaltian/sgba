using System.Buffers.Binary;
using System.Numerics;

namespace Emulotl.Switch;

public sealed class Vic( GpuMemory memory )
{
	private const int RegisterCount = 0x200;
	private const int ExecuteRegister = 0xC0;
	private const int SurfaceRegister = 0x100;
	private const int SurfaceRegistersPerSlot = 24;
	private const int ConfigurationRegister = 0x1C2;
	private const int OutputRegister = 0x1C8;

	private const int SlotCount = 8;
	private const int SlotSize = 176;
	private const int FirstSlot = 144;
	private const int OutputOffset = 16;
	private const int OutputSurfaceOffset = 32;
	private const int SlotSurfaceOffset = 64;
	private const int SlotMatrixOffset = 96;
	private const int ConfigurationSize = FirstSlot + SlotCount * SlotSize;

	private const uint Opaque = 0xC0000000;
	private const int LargestColor = 1023;
	private const int PitchAlignment = 256;

	private enum VideoFormat
	{
		Rgba = 31,
		Bgra = 32,
		Rgbx = 35,
		Planar420 = 68,
	}

	private readonly record struct Area( int Left, int Top, int Right, int Bottom )
	{
		public bool Covers( int width, int height ) => Left == 0 && Top == 0 && Right >= width && Bottom >= height;
	}

	private readonly record struct Surface( VideoFormat Format, int Kind, int BlockHeightBits, int LumaWidth, int LumaHeight, int ChromaWidth, int ChromaHeight )
	{
		public VideoPlane GetLuma( byte[] pixels ) => new( pixels, LumaWidth, LumaHeight, LumaWidth );

		public VideoPlane GetChroma( byte[] pixels ) => new( pixels, ChromaWidth * 2, ChromaHeight, ChromaWidth * 2 );

		public bool HasSize( int width, int height )
			=> LumaWidth == width && LumaHeight == height && ChromaWidth * 2 == width && ChromaHeight * 2 == height;

		public BlockLayout GetLayout( int width, int height ) => Kind == 0
			? new BlockLayout( width + PitchAlignment - 1 & -PitchAlignment, height )
			: new BlockLayout( width, height, BlockHeightBits, 0 );
	}

	private readonly VideoMemory _surfaces = new( memory );
	private readonly uint[] _registers = new uint[RegisterCount];
	private readonly byte[] _configuration = new byte[ConfigurationSize];
	private byte[] _luma = [];
	private byte[] _chroma = [];
	private byte[] _result = [];
	private uint[] _pixels = [];

	public void Write( int register, uint value )
	{
		if ( register >= RegisterCount )
			return;

		_registers[register] = value;
		if ( register == ExecuteRegister )
			Compose();
	}

	private int Read( int offset, int start, int count )
		=> (int)(BinaryPrimitives.ReadUInt64LittleEndian( _configuration.AsSpan( offset + start / 64 * 8 ) ) >> start % 64 & (1UL << count) - 1);

	private int ReadSigned( int offset, int start, int count ) => Read( offset, start, count ) << 32 - count >> 32 - count;

	private Area ReadTargetArea()
	{
		int left = Read( OutputOffset, 64, 14 );
		int right = Read( OutputOffset, 80, 14 );
		int top = Read( OutputOffset, 96, 14 );
		int bottom = Read( OutputOffset, 112, 14 );
		return new Area( Math.Min( left, right ), Math.Min( top, bottom ), Math.Max( left, right ) + 1, Math.Max( top, bottom ) + 1 );
	}

	private Surface ReadSurface( int offset ) => new( (VideoFormat)Read( offset, 0, 7 ), Read( offset, 11, 4 ), Read( offset, 15, 4 ),
		Read( offset, 64, 14 ) + 1, Read( offset, 78, 14 ) + 1, Read( offset, 96, 14 ) + 1, Read( offset, 110, 14 ) + 1 );

	private void Compose()
	{
		memory.Read( VideoMemory.GetAddress( _registers[ConfigurationRegister] ), _configuration );
		int width = Read( OutputSurfaceOffset, 32, 14 ) + 1;
		int height = Read( OutputSurfaceOffset, 46, 14 ) + 1;
		int slots = 0;
		for ( int slot = 0; slot < SlotCount; slot++ )
			slots |= Read( FirstSlot + slot * SlotSize, 0, 1 ) << slot;

		if ( BitOperations.IsPow2( slots ) && TryCopy( BitOperations.TrailingZeroCount( slots ), width, height ) )
			return;

		if ( _pixels.Length < width * height )
			_pixels = new uint[width * height];
		Array.Clear( _pixels );
		for ( ; slots != 0; slots &= slots - 1 )
			ComposeSlot( BitOperations.TrailingZeroCount( slots ), width, height );
		WriteOutput( width, height );
	}

	private bool TryCopy( int slot, int width, int height )
	{
		int offset = FirstSlot + slot * SlotSize;
		Surface source = ReadSurface( offset + SlotSurfaceOffset );
		Surface target = ReadSurface( OutputSurfaceOffset );
		if ( source.Format != VideoFormat.Planar420 || target.Format != VideoFormat.Planar420 || ReadFrameFormat( offset ) != 0 )
			return false;

		if ( !source.HasSize( width, height ) || !ReadTargetArea().Covers( width, height ) || ReadMatrix( offset ).ChangesColors )
			return false;

		ReadPlanes( slot, source );
		WritePlanes( target, width, height );
		return true;
	}

	private void ComposeSlot( int slot, int width, int height )
	{
		int offset = FirstSlot + slot * SlotSize;
		Surface source = ReadSurface( offset + SlotSurfaceOffset );
		int frameFormat = ReadFrameFormat( offset );
		if ( source.Format != VideoFormat.Planar420 || frameFormat != 0 )
		{
			EmuLog.Write( LogCategory.Hardware, LogLevel.Stub, $"VIC has no input format {(int)source.Format}, frame format {frameFormat}" );
			return;
		}

		ReadPlanes( slot, source );
		Area area = ReadTargetArea();
		int right = Math.Min( Math.Min( area.Right, width ), source.LumaWidth );
		int bottom = Math.Min( Math.Min( area.Bottom, height ), source.LumaHeight );
		int chromaStride = source.ChromaWidth * 2;
		ColorMatrix matrix = ReadMatrix( offset );
		for ( int y = area.Top; y < bottom; y++ )
		{
			ReadOnlySpan<byte> luma = _luma.AsSpan( y * source.LumaWidth, right );
			ReadOnlySpan<byte> chroma = _chroma.AsSpan( (y >> 1) * chromaStride, chromaStride );
			Span<uint> target = _pixels.AsSpan( y * width, right );
			for ( int x = area.Left; x < target.Length; x++ )
				target[x] = matrix.Convert( luma[x] << 2, chroma[x & ~1] << 2, chroma[x | 1] << 2 );
		}
	}

	private int ReadFrameFormat( int slotOffset ) => Read( slotOffset, 16, 4 );

	private void ReadPlanes( int slot, in Surface source )
	{
		VideoMemory.Reserve( ref _luma, source.LumaWidth * source.LumaHeight );
		VideoMemory.Reserve( ref _chroma, source.ChromaWidth * 2 * source.ChromaHeight );
		VideoPlane luma = source.GetLuma( _luma );
		VideoPlane chroma = source.GetChroma( _chroma );
		int register = SurfaceRegister + slot * SurfaceRegistersPerSlot;
		_surfaces.Read( _registers[register], source.GetLayout( luma.Width, luma.Height ), luma );
		_surfaces.Read( _registers[register + 1], source.GetLayout( chroma.Width, chroma.Height ), chroma );
	}

	private readonly record struct ColorMatrix( bool IsEnabled, int Shift, int Low, int High,
		int R0, int R1, int R2, int R3, int G0, int G1, int G2, int G3, int B0, int B1, int B2, int B3 )
	{
		public bool ChangesColors => IsEnabled || Low != 0 || High != LargestColor;

		public uint Convert( int x, int y, int z )
		{
			int r = x;
			int g = y;
			int b = z;
			if ( IsEnabled )
			{
				r = (x * R0 + y * R1 + z * R2 >> Shift) + R3 >> 8;
				g = (x * G0 + y * G1 + z * G2 >> Shift) + G3 >> 8;
				b = (x * B0 + y * B1 + z * B2 >> Shift) + B3 >> 8;
			}

			return Opaque | (uint)Clamp( b ) << 20 | (uint)Clamp( g ) << 10 | (uint)Clamp( r );
		}

		private int Clamp( int value ) => value < Low ? Low : value > High ? High : value;
	}

	private ColorMatrix ReadMatrix( int slotOffset )
	{
		int offset = slotOffset + SlotMatrixOffset;
		return new ColorMatrix( Read( offset, 127, 1 ) != 0, Read( offset, 60, 4 ), Read( slotOffset, 128, 10 ), Read( slotOffset, 138, 10 ),
			ReadSigned( offset, 0, 20 ), ReadSigned( offset, 64, 20 ), ReadSigned( offset, 128, 20 ), ReadSigned( offset, 192, 20 ),
			ReadSigned( offset, 20, 20 ), ReadSigned( offset, 84, 20 ), ReadSigned( offset, 148, 20 ), ReadSigned( offset, 212, 20 ),
			ReadSigned( offset, 40, 20 ), ReadSigned( offset, 104, 20 ), ReadSigned( offset, 168, 20 ), ReadSigned( offset, 232, 20 ) );
	}

	private void WriteOutput( int width, int height )
	{
		Surface target = ReadSurface( OutputSurfaceOffset );
		switch ( target.Format )
		{
			case VideoFormat.Rgba:
			case VideoFormat.Rgbx:
			case VideoFormat.Bgra:
				WriteColors( width, height, target.Format == VideoFormat.Bgra ? 2 : 0 );
				VideoPlane colors = new( _result, width * 4, height, width * 4 );
				_surfaces.Write( _registers[OutputRegister], target.GetLayout( colors.Width, height ), colors );
				break;
			case VideoFormat.Planar420:
				SplitPlanes( width, height );
				WritePlanes( target, width, height );
				break;
			default:
				EmuLog.Write( LogCategory.Hardware, LogLevel.Stub, $"VIC has no output format {(int)target.Format}" );
				break;
		}
	}

	private void WriteColors( int width, int height, int red )
	{
		Span<byte> target = VideoMemory.Reserve( ref _result, width * height * 4 );
		ReadOnlySpan<uint> pixels = _pixels.AsSpan( 0, width * height );
		for ( int i = 0; i < pixels.Length; i++ )
		{
			uint pixel = pixels[i];
			Span<byte> bytes = target.Slice( i * 4, 4 );
			bytes[red] = (byte)(pixel >> 2);
			bytes[1] = (byte)(pixel >> 12);
			bytes[red ^ 2] = (byte)(pixel >> 22);
			bytes[3] = pixel >= Opaque ? byte.MaxValue : (byte)0;
		}
	}

	private void SplitPlanes( int width, int height )
	{
		int chromaWidth = width + 1 >> 1;
		int chromaHeight = height + 1 >> 1;
		Span<byte> luma = VideoMemory.Reserve( ref _luma, width * height );
		Span<byte> chroma = VideoMemory.Reserve( ref _chroma, chromaWidth * 2 * chromaHeight );
		for ( int i = 0; i < luma.Length; i++ )
			luma[i] = (byte)(_pixels[i] >> 2);

		for ( int y = 0; y < chromaHeight; y++ )
		{
			for ( int x = 0; x < chromaWidth; x++ )
			{
				uint pixel = _pixels[y * 2 * width + x * 2];
				chroma[(y * chromaWidth + x) * 2] = (byte)(pixel >> 12);
				chroma[(y * chromaWidth + x) * 2 + 1] = (byte)(pixel >> 22);
			}
		}
	}

	private void WritePlanes( in Surface target, int width, int height )
	{
		int chromaStride = (width + 1 >> 1) * 2;
		int chromaExtent = target.ChromaWidth * 2;
		VideoPlane luma = new( _luma, Math.Min( width, target.LumaWidth ), Math.Min( height, target.LumaHeight ), width );
		VideoPlane chroma = new( _chroma, Math.Min( chromaStride, chromaExtent ), Math.Min( height + 1 >> 1, target.ChromaHeight ), chromaStride );
		_surfaces.Write( _registers[OutputRegister], target.GetLayout( target.LumaWidth, target.LumaHeight ), luma );
		_surfaces.Write( _registers[OutputRegister + 1], target.GetLayout( chromaExtent, target.ChromaHeight ), chroma );
	}
}
