using System.IO;

namespace Emulotl;

public enum LinkPacketType : byte
{
	Input = 1,
	Av = 2,
	Save = 3,
	State = 4,
	Microphone = 5,
}

public readonly record struct LinkInputPacket( int Buttons, int Touch )
{
	public byte[] Serialize()
	{
		using var stream = new MemoryStream();
		using var writer = new BinaryWriter( stream );
		writer.Write( (byte)LinkPacketType.Input );
		writer.Write( Buttons );
		writer.Write( Touch );
		return stream.ToArray();
	}

	public static LinkInputPacket Read( BinaryReader reader ) => new( reader.ReadInt32(), reader.ReadInt32() );
}

public readonly record struct LinkSavePacket( byte[] SaveData )
{
	public byte[] Serialize()
	{
		using var stream = new MemoryStream();
		using var writer = new BinaryWriter( stream );
		writer.Write( (byte)LinkPacketType.Save );
		LinkPacket.WriteBytes( writer, SaveData );
		return stream.ToArray();
	}

	public static LinkSavePacket Read( BinaryReader reader ) => new( LinkPacket.ReadBytes( reader ) );
}

public readonly record struct LinkStatePacket( int Length, byte[] Data )
{
	public byte[] Serialize()
	{
		using var stream = new MemoryStream();
		using var writer = new BinaryWriter( stream );
		writer.Write( (byte)LinkPacketType.State );
		writer.Write( Length );
		LinkPacket.WriteBytes( writer, Data );
		return stream.ToArray();
	}

	public static LinkStatePacket Read( BinaryReader reader ) => new( reader.ReadInt32(), LinkPacket.ReadBytes( reader ) );
}

public readonly record struct LinkMicrophonePacket( bool IsOpen, short[] Samples )
{
	public byte[] Serialize()
	{
		using var stream = new MemoryStream();
		using var writer = new BinaryWriter( stream );
		writer.Write( (byte)LinkPacketType.Microphone );
		writer.Write( IsOpen );
		LinkPacket.WriteSamples( writer, Samples ?? [] );
		return stream.ToArray();
	}

	public static LinkMicrophonePacket Read( BinaryReader reader ) => new( reader.ReadBoolean(), LinkPacket.ReadSamples( reader ) );
}

public sealed class LinkAvPacket
{
	public long Frame { get; init; }
	public short[] Audio { get; init; }
	public byte[] SaveData { get; init; }
	public byte[] Video { get; init; }
	public Vector2 Rumble { get; init; }

	public byte[] Serialize()
	{
		using var stream = new MemoryStream();
		using var writer = new BinaryWriter( stream );
		writer.Write( (byte)LinkPacketType.Av );
		writer.Write( Frame );
		LinkPacket.WriteSamples( writer, Audio ?? [] );
		LinkPacket.WriteBytes( writer, SaveData );
		LinkPacket.WriteBytes( writer, Video );
		writer.Write( Rumble.x );
		writer.Write( Rumble.y );
		return stream.ToArray();
	}

	public static LinkAvPacket Read( BinaryReader reader ) => new()
	{
		Frame = reader.ReadInt64(),
		Audio = LinkPacket.ReadSamples( reader ),
		SaveData = LinkPacket.ReadBytes( reader ),
		Video = LinkPacket.ReadBytes( reader ),
		Rumble = new Vector2( reader.ReadSingle(), reader.ReadSingle() ),
	};
}

internal static class LinkPacket
{
	public static bool IsAv( byte[] payload ) => (LinkPacketType)payload[0] == LinkPacketType.Av;

	public static void WriteBytes( BinaryWriter writer, ReadOnlySpan<byte> bytes )
	{
		writer.Write( bytes.Length );
		writer.Write( bytes );
	}

	public static byte[] ReadBytes( BinaryReader reader )
	{
		int length = reader.ReadInt32();
		long remaining = reader.BaseStream.Length - reader.BaseStream.Position;
		return length > 0 && length <= remaining ? reader.ReadBytes( length ) : [];
	}

	public static void WriteSamples( BinaryWriter writer, short[] samples )
	{
		byte[] bytes = new byte[samples.Length * sizeof( short )];
		Buffer.BlockCopy( samples, 0, bytes, 0, bytes.Length );
		WriteBytes( writer, bytes );
	}

	public static short[] ReadSamples( BinaryReader reader )
	{
		byte[] bytes = ReadBytes( reader );
		short[] samples = new short[bytes.Length / sizeof( short )];
		Buffer.BlockCopy( bytes, 0, samples, 0, samples.Length * sizeof( short ) );
		return samples;
	}
}
