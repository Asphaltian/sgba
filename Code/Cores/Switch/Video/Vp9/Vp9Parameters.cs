using System.Buffers.Binary;

namespace Emulotl.Switch;

[Flags]
public enum Vp9FrameFlags
{
	Key = 1,
	AfterKey = 2,
	Resized = 4,
	ErrorResilient = 8,
	AfterShown = 16,
	IntraOnly = 32,
}

[Flags]
public enum Vp9SegmentFeatures
{
	Quantizer = 1,
	FilterLevel = 2,
	Reference = 4,
	Skip = 8,
}

public enum Vp9ReferenceMode
{
	Single,
	Compound,
	Selected,
}

public sealed class Vp9Parameters
{
	public const int Size = 0x100;
	public const int SegmentCount = 8;
	public const int ReferenceCount = 3;
	public const int SelectedTransform = 4;
	public const int SwitchedFilter = 4;

	private const int SizesOffset = 0x48;
	private const int FeaturesOffset = 0x84;
	private const int FeatureDataOffset = 0xA4;

	private static ReadOnlySpan<byte> FilterCodes => [1, 0, 2, 3, SwitchedFilter];

	private readonly byte[] _data = new byte[Size];

	public Span<byte> Data => _data;
	public int StreamSize => BinaryPrimitives.ReadInt32LittleEndian( _data.AsSpan( 0x30 ) );
	public Vp9FrameFlags Flags => (Vp9FrameFlags)BinaryPrimitives.ReadInt32LittleEndian( _data.AsSpan( 0x68 ) );
	public int FilterLevel => _data[0x70];
	public int Sharpness => _data[0x71];
	public int Quantizer => _data[0x72];
	public int LumaDcDelta => (sbyte)_data[0x73];
	public int ChromaAcDelta => (sbyte)_data[0x74];
	public int ChromaDcDelta => (sbyte)_data[0x75];
	public bool IsLossless => _data[0x76] != 0;
	public int TransformMode => _data[0x77];
	public bool IsPrecise => _data[0x78] != 0;
	public int Filter => FilterCodes[Math.Min( (int)_data[0x79], SwitchedFilter )];
	public Vp9ReferenceMode ReferenceMode => (Vp9ReferenceMode)_data[0x7A];
	public int FixedReference => _data[0x7B];
	public int FirstVariableReference => _data[0x7C];
	public int SecondVariableReference => _data[0x7D];
	public int ColumnBits => _data[0x7E];
	public int RowBits => _data[0x7F];
	public bool HasSegments => _data[0x80] != 0;
	public bool UpdatesSegments => _data[0x81] != 0;
	public bool PredictsSegments => _data[0x82] != 0;
	public bool HasAbsoluteSegments => _data[0x83] != 0;
	public bool HasFilterDeltas => _data[0xE4] != 0;

	public bool IsIntra => (Flags & (Vp9FrameFlags.Key | Vp9FrameFlags.IntraOnly)) != 0;

	public bool ResetsSegments => (Flags & (Vp9FrameFlags.Key | Vp9FrameFlags.IntraOnly | Vp9FrameFlags.ErrorResilient)) != 0;

	public bool UsesPreviousVectors
	{
		get
		{
			const Vp9FrameFlags Blocking = Vp9FrameFlags.Key | Vp9FrameFlags.AfterKey | Vp9FrameFlags.Resized | Vp9FrameFlags.ErrorResilient | Vp9FrameFlags.IntraOnly;
			return (Flags & (Blocking | Vp9FrameFlags.AfterShown)) == Vp9FrameFlags.AfterShown;
		}
	}

	public int GetWidth( int surface ) => BinaryPrimitives.ReadUInt16LittleEndian( _data.AsSpan( SizesOffset + surface * 8 ) );

	public int GetHeight( int surface ) => BinaryPrimitives.ReadUInt16LittleEndian( _data.AsSpan( SizesOffset + surface * 8 + 2 ) );

	public int GetSignBias( int reference ) => _data[0x6C + reference] != 0 ? 1 : 0;

	public int GetReferenceDelta( int reference ) => (sbyte)_data[0xE5 + reference];

	public int GetModeDelta( int mode ) => (sbyte)_data[0xE9 + mode];

	public bool HasFeature( int segment, Vp9SegmentFeatures feature )
		=> HasSegments && (_data[FeaturesOffset + segment * sizeof( uint )] & (int)feature) != 0;

	public int GetFeature( int segment, int index )
		=> BinaryPrimitives.ReadInt16LittleEndian( _data.AsSpan( FeatureDataOffset + (segment * 4 + index) * sizeof( short ) ) );
}
