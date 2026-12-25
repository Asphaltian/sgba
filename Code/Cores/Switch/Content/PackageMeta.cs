using System.Buffers.Binary;

namespace Emulotl.Switch;

public enum PackageKind : byte
{
	Application = 0x80,
	Update,
	AddOn,
}

public sealed class PackageMeta
{
	private const int HeaderSize = 0x20;
	private const int ContentSize = 0x38;
	private const int ContentIdSize = 16;

	private readonly string[] _contentNames;

	public PackageKind Kind { get; }
	public ulong ApplicationId { get; }
	public uint Version { get; }
	public IReadOnlyList<string> ContentNames => _contentNames;

	public PackageMeta( ReadOnlySpan<byte> data )
	{
		Kind = (PackageKind)data[12];
		ApplicationId = BinaryPrimitives.ReadUInt64LittleEndian( Kind == PackageKind.Application ? data : data[HeaderSize..] );
		Version = BinaryPrimitives.ReadUInt32LittleEndian( data[8..] );

		ReadOnlySpan<byte> contents = data[(HeaderSize + BinaryPrimitives.ReadUInt16LittleEndian( data[14..] ))..];
		_contentNames = new string[BinaryPrimitives.ReadUInt16LittleEndian( data[16..] )];
		for ( int i = 0; i < _contentNames.Length; i++ )
			_contentNames[i] = $"{Convert.ToHexStringLower( contents.Slice( i * ContentSize + 0x20, ContentIdSize ) )}.nca";
	}
}
