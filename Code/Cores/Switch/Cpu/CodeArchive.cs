using System.IO;

namespace Emulotl.Switch;

public sealed class CodeArchive( BaseFileSystem files, string path, byte[] id )
{
	private const uint Version = 2;

	public List<StoredRegion> Read()
	{
		List<StoredRegion> regions = new();
		if ( !files.FileExists( path ) )
			return regions;

		try
		{
			using Stream stream = files.OpenRead( path );
			using BinaryReader reader = new( stream );
			if ( reader.ReadUInt32() != Version || !reader.ReadBytes( reader.ReadInt32() ).AsSpan().SequenceEqual( id ) )
				return regions;

			for ( int count = reader.ReadInt32(); count > 0; count-- )
			{
				StoredRegion region = new() { IsHot = reader.ReadBoolean(), Age = reader.ReadByte(), Weight = reader.ReadInt32(), Starts = new ulong[reader.ReadByte()] };
				ulong first = reader.ReadUInt64();
				for ( int i = 0; i < region.Starts.Length; i++ )
					region.Starts[i] = i == 0 ? first : first + (ulong)((long)reader.ReadInt32() * 4);
				regions.Add( region );
			}
		}
		catch ( EndOfStreamException ex )
		{
			EmuLog.Write( LogCategory.Core, LogLevel.Error, $"{path} is damaged: {ex.Message}" );
		}

		return regions;
	}

	public void Write( List<StoredRegion> regions )
	{
		using Stream stream = files.OpenForWriting( path );
		using BinaryWriter writer = new( stream );
		writer.Write( Version );
		writer.Write( id.Length );
		writer.Write( id );
		writer.Write( regions.Count );
		foreach ( StoredRegion region in regions )
		{
			ulong[] starts = region.Starts;
			writer.Write( region.IsHot );
			writer.Write( (byte)region.CurrentAge );
			writer.Write( region.CurrentWeight );
			writer.Write( (byte)starts.Length );
			writer.Write( starts[0] );
			for ( int i = 1; i < starts.Length; i++ )
				writer.Write( (int)((long)(starts[i] - starts[0]) / 4) );
		}
	}
}
