using System.Buffers.Binary;

namespace Emulotl.Switch;

public sealed class RendererVoice( GuestMemory memory, RendererLayout layout, VoiceScratch scratch )
{
	public const int StatusSize = 16;
	public const int BufferCount = 4;
	public const int FilterCount = 2;
	public const int MaximumChannels = 6;
	public const int NoSplitter = -1;

	private const int CoefficientCount = 16;
	private const int FilterStart = 36;
	private const int WaveSize = 56;
	private const int EndlessLoop = -1;
	private const int CountPerLoopFlag = 1;
	private const int DirectFlag = 2;

	private const int SettingsSize = 308;
	private const int WaveCountOffset = 0;
	private const int WaveIndexOffset = 4;
	private const int CoefficientOffset = 12;
	private const int CoefficientSizeOffset = 20;
	private const int MixOffset = 28;
	private const int SplitterOffset = 32;
	private const int WaveOffset = 36;
	private const int ChannelOffset = 260;
	private const int FlushOffset = 285;
	private const int DecodingOffset = 288;
	private const int QualityOffset = 290;

	private enum PlayState
	{
		Started,
		Stopped,
		Paused,
		Stopping,
	}

	private enum SampleFormat
	{
		Integer = 2,
		Float = 5,
		Adpcm = 6,
	}

	private struct WaveBuffer
	{
		public ulong Address;
		public ulong Size;
		public ulong Context;
		public int Start;
		public int End;
		public int LoopStart;
		public int LoopEnd;
		public int LoopLimit;
		public bool IsLooping;
		public bool IsEndOfStream;
		public bool IsNew;

		public readonly bool UsesLoopRange( int loops ) => loops > 0 && LoopStart != 0 && LoopEnd != 0 && LoopStart <= LoopEnd;
	}

	private readonly WaveBuffer[] _waves = new WaveBuffer[BufferCount];
	private readonly BiquadSettings[] _filters = new BiquadSettings[FilterCount];
	private readonly bool[] _wasFiltered = new bool[FilterCount];
	private readonly int[] _channelIds = new int[MaximumChannels];
	private readonly short[] _coefficients = new short[CoefficientCount];
	private PlayState _state = PlayState.Stopped;
	private PlayState _previousState = PlayState.Stopped;
	private SampleFormat _format;
	private ResamplerQuality _quality;
	private int _decodingFlags;
	private int _rate;
	private float _pitch;
	private float _volume;
	private float _previousVolume;
	private int _waveCount;
	private int _waveIndex;
	private int _flushCount;
	private bool _isUsed;
	private bool _isNew;
	private bool _isUnmapped;

	public int ChannelCount { get; private set; }
	public int MixId { get; private set; }
	public int Splitter { get; private set; }
	public bool IsEnding { get; private set; }

	public static int GetDataSize( RendererLayout layout ) => FindSettings( layout ) + SettingsSize;

	private static int FindSettings( RendererLayout layout ) => FilterStart + FilterCount * BiquadSettings.GetSize( layout.HasFloatFilters );

	public VoiceChannel GetChannel( VoiceChannel[] channels, int index ) => channels[_channelIds[index]];

	public bool Update( ReadOnlySpan<byte> data, VoiceChannel[] channels, Span<byte> status )
	{
		_isUsed = data[9] != 0;
		if ( !_isUsed )
			return true;

		ChannelCount = RendererData.ReadInt32( data, 24 );
		if ( ChannelCount is < 1 or > MaximumChannels )
			return false;

		ReadOnlySpan<byte> settings = data[FindSettings( layout )..];
		for ( int i = 0; i < ChannelCount; i++ )
		{
			_channelIds[i] = RendererData.ReadInt32( settings, ChannelOffset + i * sizeof( int ) );
			if ( (uint)_channelIds[i] >= (uint)channels.Length )
				return false;
		}

		bool isNew = data[8] != 0;
		if ( isNew )
			Initialize( channels );

		ReadSound( data );
		if ( !ReadSettings( settings ) )
			return false;

		VoiceChannel first = GetChannel( channels, 0 );
		for ( int i = 0; i < BufferCount; i++ )
			UpdateWave( ref _waves[i], settings.Slice( WaveOffset + i * WaveSize, WaveSize ) );

		_isNew |= isNew;
		if ( _isNew )
			return true;

		BinaryPrimitives.WriteUInt64LittleEndian( status, first.Played );
		BinaryPrimitives.WriteUInt32LittleEndian( status[8..], first.Consumed );
		return true;
	}

	private void Initialize( VoiceChannel[] channels )
	{
		Array.Clear( _waves );
		Array.Clear( _wasFiltered );
		_state = PlayState.Stopped;
		_previousVolume = 0f;
		_flushCount = 0;
		_isUnmapped = false;
		IsEnding = false;
		for ( int i = 0; i < ChannelCount; i++ )
			Array.Clear( GetChannel( channels, i ).Queued );
	}

	private void ReadSound( ReadOnlySpan<byte> data )
	{
		SetState( (PlayState)data[10] );
		_format = (SampleFormat)data[11];
		_rate = RendererData.ReadInt32( data, 12 );
		_pitch = RendererData.ReadSingle( data, 28 );
		_volume = RendererData.ReadSingle( data, 32 );
		int size = BiquadSettings.GetSize( layout.HasFloatFilters );
		for ( int i = 0; i < FilterCount; i++ )
			_filters[i] = BiquadSettings.Read( data[(FilterStart + i * size)..], layout.HasFloatFilters );
	}

	private bool ReadSettings( ReadOnlySpan<byte> settings )
	{
		_waveCount = RendererData.ReadInt32( settings, WaveCountOffset );
		_waveIndex = RendererData.ReadInt32( settings, WaveIndexOffset );
		if ( layout.HasVoiceFlush )
			_flushCount += settings[FlushOffset];
		if ( _flushCount > 0 && (uint)_waveIndex >= BufferCount )
			return false;

		MixId = RendererData.ReadInt32( settings, MixOffset );
		Splitter = layout.HasSplitters ? RendererData.ReadInt32( settings, SplitterOffset ) : NoSplitter;
		_decodingFlags = layout.HasDecodingFlags ? RendererData.ReadInt16( settings, DecodingOffset ) : 0;
		_quality = layout.HasLoopRanges ? (ResamplerQuality)settings[QualityOffset] : ResamplerQuality.Normal;
		if ( _format == SampleFormat.Adpcm )
			ReadCoefficients( RendererData.ReadUInt64( settings, CoefficientOffset ), RendererData.ReadUInt64( settings, CoefficientSizeOffset ) );
		return true;
	}

	private void ReadCoefficients( ulong address, ulong size )
	{
		Array.Clear( _coefficients );
		int count = (int)Math.Min( size / sizeof( short ), CoefficientCount );
		if ( !RendererData.IsMapped( memory, address, size ) )
			return;

		for ( int i = 0; i < count; i++ )
			_coefficients[i] = (short)memory.Read16( address + (ulong)i * sizeof( short ) );
	}

	private void SetState( PlayState state )
	{
		PlayState current = _state;
		_previousState = current;
		if ( state != PlayState.Stopped )
			_state = state;
		else if ( current != PlayState.Stopped )
			_state = PlayState.Stopping;
	}

	private void UpdateWave( ref WaveBuffer wave, ReadOnlySpan<byte> data )
	{
		bool isSent = data[26] != 0;
		if ( isSent && !_isUnmapped )
			return;

		ulong size = RendererData.ReadUInt64( data, 8 );
		int start = RendererData.ReadInt32( data, 16 );
		int end = RendererData.ReadInt32( data, 20 );
		if ( start < 0 || end < 0 || FindSize( Math.Max( start, end ) ) > size )
			return;

		wave.Address = RendererData.ReadUInt64( data, 0 );
		wave.Size = size;
		wave.Start = start;
		wave.End = end;
		wave.IsLooping = data[24] != 0;
		wave.IsEndOfStream = data[25] != 0;
		wave.LoopLimit = layout.HasLoopRanges ? RendererData.ReadInt32( data, 28 ) : EndlessLoop;
		wave.LoopStart = layout.HasLoopRanges ? RendererData.ReadInt32( data, 48 ) : 0;
		wave.LoopEnd = layout.HasLoopRanges ? RendererData.ReadInt32( data, 52 ) : 0;
		wave.Context = layout.HasLoopContext ? RendererData.ReadUInt64( data, 32 ) : 0;
		wave.IsNew = true;
		_isUnmapped = size > 0 && !RendererData.IsMapped( memory, wave.Address, size );
	}

	private ulong FindSize( int samples ) => _format switch
	{
		SampleFormat.Integer => (ulong)samples * sizeof( short ),
		SampleFormat.Float => (ulong)samples * sizeof( float ),
		SampleFormat.Adpcm => AdpcmState.DataSize( samples ),
		_ => ulong.MaxValue,
	};

	public bool Prepare( VoiceChannel[] channels )
	{
		if ( !_isUsed || _waveCount == 0 || _isUnmapped )
			return false;

		if ( _isNew )
		{
			for ( int i = 0; i < ChannelCount; i++ )
				GetChannel( channels, i ).Reset();
			_previousVolume = _volume;
			_isNew = false;
		}

		Flush( channels );
		if ( _state == PlayState.Started )
		{
			IsEnding = false;
			Queue( channels );
			return GetChannel( channels, 0 ).HasQueued();
		}

		if ( _state == PlayState.Stopping )
		{
			Stop( channels );
			_state = PlayState.Stopped;
		}

		IsEnding = _previousState == PlayState.Started;
		return IsEnding;
	}

	private void Flush( VoiceChannel[] channels )
	{
		for ( ; _flushCount > 0; _flushCount-- )
		{
			_waves[_waveIndex].IsNew = false;
			for ( int channel = 0; channel < ChannelCount; channel++ )
				GetChannel( channels, channel ).Skip( _waveIndex );
			_waveIndex = (_waveIndex + 1) % BufferCount;
		}
	}

	private void Queue( VoiceChannel[] channels )
	{
		for ( int i = 0; i < BufferCount; i++ )
		{
			if ( !_waves[i].IsNew )
				continue;

			for ( int channel = 0; channel < ChannelCount; channel++ )
				GetChannel( channels, channel ).Queued[i] = true;
			_waves[i].IsNew = false;
		}
	}

	private void Stop( VoiceChannel[] channels )
	{
		for ( int i = 0; i < BufferCount; i++ )
		{
			_waves[i].IsNew = false;
			for ( int channel = 0; channel < ChannelCount; channel++ )
				GetChannel( channels, channel ).Skip( i );
		}

		for ( int channel = 0; channel < ChannelCount; channel++ )
			GetChannel( channels, channel ).Rewind();
	}

	public void Render( VoiceChannel channel, int index, Span<float> target )
	{
		Decode( channel, index, target );
		for ( int i = 0; i < FilterCount; i++ )
		{
			if ( !_filters[i].IsEnabled )
				continue;
			if ( !_wasFiltered[i] )
				channel.Filters[i] = default;
			channel.Filters[i].Process( target, _filters[i] );
		}

		SampleMath.ScaleRamp( target, _previousVolume, _volume );
	}

	public void Commit()
	{
		_previousVolume = IsEnding ? 0f : _volume;
		if ( IsEnding )
			return;

		for ( int i = 0; i < FilterCount; i++ )
			_wasFiltered[i] = _filters[i].IsEnabled;
	}

	private void Decode( VoiceChannel channel, int index, Span<float> target )
	{
		target.Clear();
		int taps = VoiceResampler.CountTaps( _quality );
		float ratio = (float)_rate / layout.Rate * _pitch;
		float length = channel.Fraction + ratio * target.Length;
		if ( !(ratio >= 0f && length + taps <= VoiceScratch.SourceCapacity) )
			return;

		int needed = (int)length;
		if ( (_decodingFlags & DirectFlag) != 0 )
		{
			Span<float> direct = scratch.Source.AsSpan( 0, needed );
			int count = Math.Min( DecodeWaves( channel, index, direct ), target.Length );
			direct[..count].CopyTo( target );
			return;
		}

		Span<float> source = scratch.Source;
		channel.History.AsSpan( 0, taps ).CopyTo( source );
		Span<float> fresh = source.Slice( taps, needed );
		fresh[DecodeWaves( channel, index, fresh )..].Clear();
		VoiceResampler.Resample( target, source, ratio, ref channel.Fraction, _quality );
		source.Slice( needed, taps ).CopyTo( channel.History );
	}

	private int DecodeWaves( VoiceChannel channel, int index, Span<float> target )
	{
		int decoded = 0;
		while ( decoded < target.Length && channel.Queued[channel.Current] )
		{
			ref WaveBuffer wave = ref _waves[channel.Current];
			bool usesLoopRange = wave.UsesLoopRange( channel.LoopCount );
			int start = usesLoopRange ? wave.LoopStart : wave.Start;
			int length = (usesLoopRange ? wave.LoopEnd : wave.End) - start;
			int count = Math.Max( Math.Min( target.Length - decoded, length - channel.Offset ), 0 );
			if ( count > 0 && !DecodeWave( channel, index, wave, start + channel.Offset, target.Slice( decoded, count ) ) )
				count = 0;

			decoded += count;
			channel.Offset += count;
			channel.Played += (ulong)count;
			if ( count > 0 && channel.Offset < length )
				continue;

			channel.Offset = 0;
			if ( !wave.IsLooping )
			{
				channel.Finish( wave.IsEndOfStream );
				continue;
			}

			channel.LoopCount++;
			if ( wave.LoopLimit >= 0 && (count == 0 || channel.LoopCount > wave.LoopLimit) )
				channel.Finish( wave.IsEndOfStream );
			if ( count == 0 )
				break;
			if ( (_decodingFlags & CountPerLoopFlag) != 0 )
				channel.Played = 0;
		}

		return decoded;
	}

	private bool DecodeWave( VoiceChannel channel, int index, in WaveBuffer wave, int start, Span<float> target )
	{
		if ( _format != SampleFormat.Adpcm )
			return DecodeSamples( index, wave, start, target );

		if ( channel.Offset == 0 && RendererData.IsMapped( memory, wave.Context, AdpcmState.Size ) )
		{
			Span<byte> context = stackalloc byte[AdpcmState.Size];
			memory.Read( wave.Context, context );
			channel.Adpcm = AdpcmState.Read( context );
		}

		int first = AdpcmState.FindByte( start );
		if ( !TryRead( wave.Address + (ulong)first, (int)AdpcmState.DataSize( start + target.Length ) - first, out ReadOnlySpan<byte> data ) )
			return false;

		channel.Adpcm.Decode( target, data, start, _coefficients );
		return true;
	}

	private bool DecodeSamples( int index, in WaveBuffer wave, int start, Span<float> target )
	{
		int sampleSize = _format == SampleFormat.Float ? sizeof( float ) : sizeof( short );
		int stride = ChannelCount * sampleSize;
		if ( !TryRead( wave.Address + (ulong)start * (ulong)stride, target.Length * stride, out ReadOnlySpan<byte> data ) )
			return false;

		int at = index * sampleSize;
		for ( int i = 0; i < target.Length; i++, at += stride )
		{
			target[i] = _format == SampleFormat.Integer
				? RendererData.ReadInt16( data, at )
				: (short)Math.Clamp( RendererData.ReadSingle( data, at ) * short.MaxValue, short.MinValue, short.MaxValue );
		}

		return true;
	}

	private bool TryRead( ulong address, int size, out ReadOnlySpan<byte> data )
	{
		data = default;
		if ( size > scratch.Data.Length || !RendererData.IsMapped( memory, address, (ulong)size ) )
			return false;

		Span<byte> target = scratch.Data.AsSpan( 0, size );
		memory.Read( address, target );
		data = target;
		return true;
	}
}
