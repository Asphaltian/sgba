using System.Buffers.Binary;
using System.IO;

namespace Emulotl.Switch;

public sealed class H264Unit( GpuMemory memory, NvdecRegisters registers )
{
	private const int SetupSize = 0x300;
	private const int ReferenceCount = 16;
	private const int ReferenceSize = 16;
	private const int StreamSizeOffset = 0x48;
	private const int LumaStartOffset = 0x9C;
	private const int ChromaStartOffset = 0xA8;
	private const int FlagsOffset = 0xB0;
	private const int OrderOffset = 0xB8;
	private const int ReferencesOffset = 0xC0;
	private const int SmallScalingOffset = 0x1C0;
	private const int LargeScalingOffset = 0x220;
	private const int BlockHeightBits = 1;

	private readonly VideoMemory _surfaces = new( memory );
	private readonly byte[] _setup = new byte[SetupSize];
	private readonly PictureParameters _parameters = new();
	private readonly VideoDecoder _decoder = new();
	private readonly Dictionary<ulong, VideoPicture> _pictures = new();
	private byte[] _stream = [];

	private uint ReadSetup( int offset ) => BinaryPrimitives.ReadUInt32LittleEndian( _setup.AsSpan( offset ) );

	private static int Extract( ulong flags, int start, int count ) => (int)(flags >> start) & (1 << count) - 1;

	private static int ExtractSigned( ulong flags, int start, int count ) => (int)((long)(flags << 64 - start - count) >> 64 - count);

	public void Decode()
	{
		registers.Read( NvdecRegisters.Setup, _setup );
		ulong flags = BinaryPrimitives.ReadUInt64LittleEndian( _setup.AsSpan( FlagsOffset ) );
		if ( (flags & 1) != 0 || Extract( flags, 5, 1 ) != 0 )
		{
			EmuLog.Write( LogCategory.Hardware, LogLevel.Stub, "Interlaced video is not supported" );
			return;
		}

		ReadParameters( flags );
		int surface = Extract( flags, 34, 7 );
		if ( surface >= NvdecRegisters.SurfaceCount || _parameters.WidthInMacroblocks == 0 || _parameters.HeightInMacroblocks == 0 )
			return;

		VideoPicture target = GetPicture( surface );
		ReadReferences( target );

		int size = (int)ReadSetup( StreamSizeOffset );
		Span<byte> stream = VideoMemory.Reserve( ref _stream, size );
		registers.Read( NvdecRegisters.Stream, stream );
		try
		{
			_decoder.Decode( _parameters, target, stream );
		}
		catch ( InvalidDataException exception )
		{
			EmuLog.Write( LogCategory.Hardware, LogLevel.Warn, $"Video frame damaged: {exception.Message}" );
		}

		WritePicture( target, surface );
	}

	private void ReadParameters( ulong flags )
	{
		PictureParameters parameters = _parameters;
		parameters.OrderBits = (int)ReadSetup( 0x58 ) + 4;
		parameters.IsDeltaOrderZero = ReadSetup( 0x5C ) != 0;
		parameters.WidthInMacroblocks = (int)ReadSetup( 0x64 );
		parameters.HeightInMacroblocks = (int)ReadSetup( 0x68 );
		parameters.IsCabac = ReadSetup( 0x70 ) != 0;
		parameters.IsOrderPresent = ReadSetup( 0x74 ) != 0;
		parameters.ReferenceCounts[0] = (int)ReadSetup( 0x78 ) + 1;
		parameters.ReferenceCounts[1] = (int)ReadSetup( 0x7C ) + 1;
		parameters.IsDeblockingControlled = ReadSetup( 0x80 ) != 0;
		parameters.HasRedundantCount = ReadSetup( 0x84 ) != 0;
		parameters.AllowsLargeTransform = ReadSetup( 0x88 ) != 0;
		parameters.InfersLargeDirect = Extract( flags, 1, 1 ) != 0;
		parameters.IsWeighted = Extract( flags, 2, 1 ) != 0;
		parameters.IsIntraConstrained = Extract( flags, 3, 1 ) != 0;
		parameters.FrameNumberBits = Extract( flags, 8, 4 ) + 4;
		parameters.HasChroma = Extract( flags, 12, 2 ) != 0;
		parameters.OrderType = Extract( flags, 14, 2 );
		parameters.InitialQuantizer = ExtractSigned( flags, 16, 6 ) + 26;
		parameters.FirstChromaOffset = ExtractSigned( flags, 22, 5 );
		parameters.SecondChromaOffset = ExtractSigned( flags, 27, 5 );
		parameters.BiWeighting = Extract( flags, 32, 2 );
		parameters.Order = Math.Min( (int)ReadSetup( OrderOffset ), (int)ReadSetup( OrderOffset + 4 ) );
		_setup.AsSpan( SmallScalingOffset, parameters.SmallScaling.Length ).CopyTo( parameters.SmallScaling );
		_setup.AsSpan( LargeScalingOffset, parameters.LargeScaling.Length ).CopyTo( parameters.LargeScaling );
	}

	private void ReadReferences( VideoPicture target )
	{
		_parameters.References.Clear();
		for ( int i = 0; i < ReferenceCount; i++ )
		{
			int offset = ReferencesOffset + i * ReferenceSize;
			uint flags = ReadSetup( offset );
			int surface = (int)(flags & 0x7F);
			bool isUsed = (flags >> 12 & 3) != 0;
			if ( !isUsed || surface >= NvdecRegisters.SurfaceCount || GetPicture( surface ) is not { } picture || picture == target )
				continue;

			int order = Math.Min( (int)ReadSetup( offset + 4 ), (int)ReadSetup( offset + 8 ) );
			_parameters.References.Add( new PictureReference( picture, (int)ReadSetup( offset + 12 ), order, (flags >> 14 & 1) != 0 ) );
		}
	}

	private VideoPicture GetPicture( int surface )
	{
		ulong source = registers.GetSource( NvdecRegisters.Luma + surface );
		int width = _parameters.WidthInMacroblocks * 16;
		int height = _parameters.HeightInMacroblocks * 16;
		if ( _pictures.TryGetValue( source, out VideoPicture picture ) && picture.Width == width && picture.Height == height )
			return picture;
		return _pictures[source] = new VideoPicture( width, height );
	}

	private void WritePicture( VideoPicture picture, int surface )
	{
		uint luma = registers[NvdecRegisters.Luma + surface] + ReadSetup( LumaStartOffset );
		uint chroma = registers[NvdecRegisters.Chroma + surface] + ReadSetup( ChromaStartOffset );
		BlockLayout lumaLayout = new( picture.Width, picture.Height, BlockHeightBits, 0 );
		BlockLayout chromaLayout = new( picture.Width, picture.Height / 2, BlockHeightBits, 0 );
		_surfaces.Write( luma, lumaLayout, picture.GetPlane( 0 ) );
		_surfaces.WritePairs( chroma, chromaLayout, picture.GetPlane( 1 ), picture.GetPlane( 2 ) );
	}
}
