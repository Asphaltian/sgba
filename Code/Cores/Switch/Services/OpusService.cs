using System.Buffers.Binary;
using System.IO;

namespace Emulotl.Switch;

public sealed class OpusDecoderManager : Service
{
	private const uint InvalidStreamCount = 111 | 1000 << 9;
	private const uint InvalidSampleRate = 111 | 1001 << 9;
	private const uint InvalidChannelCount = 111 | 1002 << 9;
	private const uint LargeFrames = 1;
	private const int MaximumChannels = 255;
	private const int StereoMappings = 2;

	private readonly record struct Settings( int Rate, int Channels, int Streams, int StereoStreams, uint Flags, byte[] Mapping );

	public override uint Handle( IpcCall call )
	{
		switch ( call.Command )
		{
			case 0:
			case 4:
				return OpenDecoder( call, ReadSettings( call, call.Command == 4 ), StereoMappings );
			case 1:
			case 5:
				return GetBufferSize( call, ReadSettings( call, call.Command == 5 ), StereoMappings );
			case 2:
			case 6:
				return OpenDecoder( call, ReadStreamSettings( call, call.Command == 6 ), MaximumChannels );
			case 3:
			case 7:
				return GetBufferSize( call, ReadStreamSettings( call, call.Command == 7 ), MaximumChannels );
			case 8:
				return GetBufferSize( call, ReadSettings( call, true ), StereoMappings, true );
			case 9:
				return GetBufferSize( call, ReadStreamSettings( call, true ), MaximumChannels, true );
			default:
				return Unsupported( call );
		}
	}

	private static Settings ReadSettings( IpcCall call, bool hasFlags )
	{
		int rate = call.ReadInt32();
		int channels = call.ReadInt32();
		return new Settings( rate, channels, 1, channels - 1, hasFlags ? call.ReadUInt32() : 0, [0, 1] );
	}

	private static Settings ReadStreamSettings( IpcCall call, bool hasFlags )
	{
		byte[] data = call.ReadBytes( call.Sent( 0 ) );
		return new Settings( Word( data, 0 ), Word( data, 1 ), Word( data, 2 ), Word( data, 3 ), hasFlags ? (uint)Word( data, 4 ) : 0, data[(hasFlags ? 24 : 16)..] );
	}

	private static int Word( byte[] data, int index ) => BinaryPrimitives.ReadInt32LittleEndian( data.AsSpan( index * sizeof( int ) ) );

	private static uint Check( Settings settings, int maximumChannels )
	{
		if ( settings.Rate is not (8000 or 12000 or 16000 or 24000 or 48000) )
			return InvalidSampleRate;
		if ( settings.Channels <= 0 || settings.Channels > maximumChannels )
			return InvalidChannelCount;

		bool isValid = settings.Streams > 0 && settings.StereoStreams >= 0 && settings.StereoStreams <= settings.Streams
			&& settings.Streams + settings.StereoStreams <= settings.Channels;
		return isValid ? 0 : InvalidStreamCount;
	}

	private static uint OpenDecoder( IpcCall call, Settings settings, int maximumChannels )
	{
		uint result = Check( settings, maximumChannels );
		if ( result != 0 )
			return result;

		return Open( call, new OpusDecoderService( new OpusDecoder( settings.Rate, settings.Channels, settings.Streams, settings.StereoStreams, settings.Mapping ) ) );
	}

	private static uint GetBufferSize( IpcCall call, Settings settings, int maximumChannels, bool isForProcessor = false )
	{
		uint result = Check( settings, maximumChannels );
		if ( result != 0 )
			return result;

		bool isSingle = maximumChannels == StereoMappings;
		int decoder = isForProcessor ? 0 : isSingle ? DecoderSize( settings.Channels ) : StreamDecoderSize( settings.Streams, settings.StereoStreams );
		int input = isSingle ? 1536 : Align( settings.Streams * 1500, 64 );
		int frame = (settings.Flags & LargeFrames) != 0 ? 5760 : 1920;
		return Reply( call, (uint)(decoder + input + Align( settings.Channels * frame / (48000 / settings.Rate), 64 )) );
	}

	private static int StreamDecoderSize( int streams, int stereoStreams )
		=> (DecoderSize( 1 ) - SharedSize( 1 )) * (streams - stereoStreams) + (DecoderSize( 2 ) - SharedSize( 2 )) * stereoStreams + 0xB920;

	private static int DecoderSize( int channels ) => (SharedSize( channels ) | 0x50) + 0x2160 + (0x2030 + 120 * 4) * channels + 21 * 16 + 0x54;

	private static int SharedSize( int channels ) => channels * 0x800 + 0x4800;

	private static int Align( int value, int alignment ) => value + alignment - 1 & -alignment;
}

public sealed class OpusDecoderService( OpusDecoder decoder ) : Service
{
	private const uint InvalidLength = 111 | 3 << 9;
	private const uint InvalidPacket = 111 | 133 << 9;
	private const int HeaderSize = 8;

	private short[] _samples = [];
	private byte[] _output = [];

	public override uint Handle( IpcCall call )
	{
		switch ( call.Command )
		{
			case 0:
			case 2:
				return Decode( call, false, false );
			case 1:
			case 3:
				return 0;
			case 4:
			case 5:
				return Decode( call, true, false );
			case >= 6 and <= 9:
				return Decode( call, true, call.ReadBool() );
			default:
				return Unsupported( call );
		}
	}

	private uint Decode( IpcCall call, bool isTimed, bool isReset )
	{
		ReadOnlySpan<byte> input = call.View( call.Sent( 0 ) );
		if ( input.Length < HeaderSize )
			return InvalidLength;

		uint length = BinaryPrimitives.ReadUInt32BigEndian( input );
		if ( length > input.Length - HeaderSize )
			return InvalidLength;

		ReadOnlySpan<byte> packet = input.Slice( HeaderSize, (int)length );
		int count = decoder.CountSamples( packet );
		if ( count <= 0 )
			return InvalidPacket;

		int size = count * decoder.Channels * sizeof( short );
		IpcBuffer target = call.Received( 0 );
		if ( (ulong)size > target.Size )
			return InvalidLength;

		if ( isReset )
			decoder.Reset();
		if ( _output.Length < size )
		{
			_output = new byte[size];
			_samples = new short[size / sizeof( short )];
		}

		try
		{
			decoder.Decode( packet, _samples, count );
		}
		catch ( InvalidDataException )
		{
			return InvalidPacket;
		}

		Buffer.BlockCopy( _samples, 0, _output, 0, size );
		call.WriteBytes( target, _output.AsSpan( 0, size ) );
		call.Write( HeaderSize + length );
		call.Write( count );
		if ( isTimed )
			call.Write( 0L );
		return 0;
	}
}
