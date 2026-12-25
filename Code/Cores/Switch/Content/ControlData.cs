using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace Emulotl.Switch;

public static class ControlData
{
	private const int TitleSize = 0x300;
	private const int TitleCount = 16;
	private const int NameSize = 0x200;
	private const int CompressedTitleCount = 32;
	private const int CompressionOffset = 0x3215;

	public static ProgramAssets Read( ReadOnlySpan<byte> control, byte[] icon )
	{
		bool isCompressed = control.Length > CompressionOffset && control[CompressionOffset] == 1;
		ReadOnlySpan<byte> titles = isCompressed ? Decompress( control ) : control[..Math.Min( control.Length, TitleCount * TitleSize )];
		for ( ; titles.Length >= TitleSize; titles = titles[TitleSize..] )
		{
			ReadOnlySpan<byte> entry = titles[..TitleSize];
			string title = ReadText( entry[..NameSize] );
			if ( title.Length > 0 )
				return new ProgramAssets( title, ReadText( entry[NameSize..] ), icon );
		}

		return new ProgramAssets( null, null, icon );
	}

	private static byte[] Decompress( ReadOnlySpan<byte> control )
	{
		byte[] titles = new byte[CompressedTitleCount * TitleSize];
		using MemoryStream source = new( control.Slice( sizeof( ushort ), BinaryPrimitives.ReadUInt16LittleEndian( control ) ).ToArray() );
		using DeflateStream stream = new( source, CompressionMode.Decompress );
		stream.ReadExactly( titles );
		return titles;
	}

	private static string ReadText( ReadOnlySpan<byte> text )
	{
		int end = text.IndexOf( (byte)0 );
		return Encoding.UTF8.GetString( end < 0 ? text : text[..end] ).Trim();
	}
}
