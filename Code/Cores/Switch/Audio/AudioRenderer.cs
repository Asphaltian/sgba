using System.Buffers.Binary;

namespace Emulotl.Switch;

public sealed class AudioRenderer : IAudioSource
{
	private const uint InvalidUpdate = 153 | 41 << 9;
	private const uint InvalidMixOrder = 153 | 43 << 9;
	private const int HeaderSize = 64;
	private const int BehaviorSize = 16;
	private const int BehaviorStatusSize = 176;
	private const int PoolSize = 32;
	private const int PoolStatusSize = 16;
	private const int PerformanceSize = 16;
	private const int FrameStatusSize = 16;
	private const int PartialMixHeaderSize = 32;
	private const int RequestDetach = 2;
	private const int Detached = 3;
	private const int RequestAttach = 4;
	private const int Attached = 5;

	private enum Section
	{
		Behavior = 1,
		Pools,
		Voices,
		Channels,
		Effects,
		Mixes,
		Sinks,
		Performance,
		Splitters,
		Frames,
		Total = 15,
	}

	private enum Visit : byte
	{
		None,
		Started,
		Finished,
	}

	private readonly Kernel _kernel;
	private readonly RendererLayout _layout;
	private readonly int _poolCount;
	private readonly RendererVoice[] _voices;
	private readonly VoiceChannel[] _channels;
	private readonly RendererMix[] _mixes;
	private readonly RendererSink[] _sinks;
	private readonly RendererEffect[] _effects;
	private readonly SplitterTable _splitters;
	private readonly int[] _mixOrder;
	private readonly Visit[] _visits;
	private readonly float[][] _buffers;
	private readonly float[] _tails;
	private readonly float[] _voiceSamples;
	private readonly float[] _filtered;
	private readonly byte[] _output;
	private readonly float _decay;
	private byte[] _input = [];
	private int _inputSize;
	private int _firstOrdered;
	private ulong _frames;
	private bool _isStarted;

	public KernelEvent Rendered { get; }
	public RendererLayout Layout => _layout;
	public ReadOnlySpan<byte> Output => _output;

	public bool IsStarted
	{
		get => _isStarted;
		set
		{
			_isStarted = value;
			if ( value )
				_frames = 0;
		}
	}

	public AudioRenderer( Kernel kernel, RendererLayout layout )
	{
		_kernel = kernel;
		_layout = layout;
		_poolCount = layout.EffectCount + layout.VoiceCount * RendererVoice.BufferCount;
		_voices = new RendererVoice[layout.VoiceCount];
		_channels = new VoiceChannel[layout.VoiceCount];
		_mixes = new RendererMix[layout.MixCount];
		_mixOrder = new int[layout.MixCount];
		_visits = new Visit[layout.MixCount];
		_sinks = new RendererSink[layout.SinkCount];
		_effects = new RendererEffect[layout.EffectCount];
		_splitters = new SplitterTable( layout );
		VoiceScratch scratch = new();
		for ( int i = 0; i < _voices.Length; i++ )
			(_voices[i], _channels[i]) = (new RendererVoice( kernel.Memory, layout, scratch ), new VoiceChannel());
		for ( int i = 0; i < _mixes.Length; i++ )
			_mixes[i] = new RendererMix( layout.EffectCount );
		for ( int i = 0; i < _sinks.Length; i++ )
			_sinks[i] = new RendererSink( kernel.Memory );
		for ( int i = 0; i < _effects.Length; i++ )
			_effects[i] = RendererEffect.Create( kernel.Memory, layout, EffectKind.None );

		_buffers = new float[layout.BufferCount][];
		for ( int i = 0; i < _buffers.Length; i++ )
			_buffers[i] = new float[layout.SampleCount];
		_tails = new float[layout.BufferCount];
		_voiceSamples = new float[layout.SampleCount];
		_filtered = new float[layout.SampleCount];
		_decay = layout.Rate == AudioMixer.Rate ? 0.962189f : 0.943695f;
		_output = new byte[HeaderSize + _poolCount * PoolStatusSize + layout.VoiceCount * RendererVoice.StatusSize
			+ layout.EffectCount * EffectStatusSize + layout.SinkCount * RendererSink.StatusSize + PerformanceSize + BehaviorStatusSize
			+ (layout.HasFrameCount ? FrameStatusSize : 0)];
		Rendered = new KernelEvent( kernel );
	}

	private int EffectStatusSize => RendererEffect.StatusSize + (_layout.HasEffectResults ? RendererEffect.ResultSize : 0);

	public Span<byte> ReserveInput( int size )
	{
		if ( _input.Length < size )
			_input = new byte[size];
		_inputSize = size;
		return _input.AsSpan( 0, size );
	}

	public uint Update()
	{
		if ( _inputSize < HeaderSize )
			return InvalidUpdate;

		int at = HeaderSize;
		int voiceSize = RendererVoice.GetDataSize( _layout );
		if ( !TryTake( ref at, Section.Behavior, BehaviorSize, out _ )
			|| !TryTake( ref at, Section.Pools, _poolCount * PoolSize, out ReadOnlySpan<byte> pools )
			|| !TryTake( ref at, Section.Channels, _channels.Length * VoiceChannel.DataSize, out ReadOnlySpan<byte> channels )
			|| !TryTake( ref at, Section.Voices, _voices.Length * voiceSize, out ReadOnlySpan<byte> voices )
			|| !TryTake( ref at, Section.Effects, _effects.Length * RendererEffect.DataSize, out ReadOnlySpan<byte> effects )
			|| !TryTake( ref at, Section.Splitters, GetSize( Section.Splitters ), out ReadOnlySpan<byte> splitters )
			|| !TryTake( ref at, Section.Mixes, GetSize( Section.Mixes ), out ReadOnlySpan<byte> mixes )
			|| !TryTake( ref at, Section.Sinks, _sinks.Length * RendererSink.DataSize, out ReadOnlySpan<byte> sinks )
			|| !TryTake( ref at, Section.Performance, PerformanceSize, out _ )
			|| at != GetSize( Section.Total ) )
			return InvalidUpdate;

		Array.Clear( _output );
		Span<byte> output = _output.AsSpan( HeaderSize );
		for ( int i = 0; i < _poolCount; i++ )
			WritePool( pools.Slice( i * PoolSize, PoolSize ), Take( ref output, PoolStatusSize ) );
		for ( int i = 0; i < _channels.Length; i++ )
			_channels[i].Update( channels.Slice( i * VoiceChannel.DataSize, VoiceChannel.DataSize ) );
		for ( int i = 0; i < _voices.Length; i++ )
		{
			if ( !_voices[i].Update( voices.Slice( i * voiceSize, voiceSize ), _channels, Take( ref output, RendererVoice.StatusSize ) ) )
				return InvalidUpdate;
		}

		for ( int i = 0; i < _effects.Length; i++ )
			UpdateEffect( ref _effects[i], effects.Slice( i * RendererEffect.DataSize, RendererEffect.DataSize ), Take( ref output, EffectStatusSize ) );
		if ( !_splitters.Update( splitters ) || !UpdateMixes( mixes ) )
			return InvalidUpdate;
		if ( !OrderMixes() )
			return InvalidMixOrder;

		for ( int i = 0; i < _sinks.Length; i++ )
			_sinks[i].Update( sinks.Slice( i * RendererSink.DataSize, RendererSink.DataSize ), Take( ref output, RendererSink.StatusSize ) );
		if ( _layout.HasFrameCount )
			BinaryPrimitives.WriteUInt64LittleEndian( _output.AsSpan( _output.Length - FrameStatusSize ), _frames );

		WriteHeader();
		Rendered.Clear();
		return 0;
	}

	private int GetSize( Section section ) => RendererData.ReadInt32( _input, (int)section * sizeof( int ) );

	private bool TryTake( ref int at, Section section, int size, out ReadOnlySpan<byte> data )
	{
		data = default;
		if ( size < 0 || GetSize( section ) != size || size > _inputSize - at )
			return false;

		data = _input.AsSpan( at, size );
		at += size;
		return true;
	}

	private static Span<byte> Take( ref Span<byte> data, int size )
	{
		Span<byte> part = data[..size];
		data = data[size..];
		return part;
	}

	private static void WritePool( ReadOnlySpan<byte> data, Span<byte> status )
		=> BinaryPrimitives.WriteInt32LittleEndian( status, RendererData.ReadInt32( data, 16 ) switch
		{
			RequestAttach => Attached,
			RequestDetach => Detached,
			_ => 0,
		} );

	private void UpdateEffect( ref RendererEffect effect, ReadOnlySpan<byte> data, Span<byte> status )
	{
		EffectKind kind = (EffectKind)data[0];
		if ( effect.Kind != kind )
			effect = RendererEffect.Create( _kernel.Memory, _layout, kind );

		effect.Update( data );
		effect.WriteStatus( status, IsStarted );
		if ( _layout.HasEffectResults )
			effect.WriteResult( status[RendererEffect.StatusSize..] );
	}

	private void WriteHeader()
	{
		_input.AsSpan( 0, sizeof( int ) ).CopyTo( _output );
		WriteSize( Section.Behavior, BehaviorStatusSize );
		WriteSize( Section.Pools, _poolCount * PoolStatusSize );
		WriteSize( Section.Voices, _voices.Length * RendererVoice.StatusSize );
		WriteSize( Section.Effects, _effects.Length * EffectStatusSize );
		WriteSize( Section.Sinks, _sinks.Length * RendererSink.StatusSize );
		WriteSize( Section.Performance, PerformanceSize );
		WriteSize( Section.Frames, _layout.HasFrameCount ? FrameStatusSize : 0 );
		WriteSize( Section.Total, _output.Length );
	}

	private void WriteSize( Section section, int size ) => BinaryPrimitives.WriteInt32LittleEndian( _output.AsSpan( (int)section * sizeof( int ) ), size );

	private bool UpdateMixes( ReadOnlySpan<byte> data )
	{
		int count = _mixes.Length;
		if ( _layout.HasPartialMixes )
		{
			if ( data.Length < PartialMixHeaderSize )
				return false;
			count = RendererData.ReadInt32( data, 4 );
			data = data[PartialMixHeaderSize..];
		}

		if ( count < 0 || data.Length != (long)count * RendererMix.DataSize )
			return false;

		for ( int i = 0; i < count; i++ )
		{
			ReadOnlySpan<byte> mix = data.Slice( i * RendererMix.DataSize, RendererMix.DataSize );
			int id = _layout.HasPartialMixes ? RendererMix.FindId( mix ) : i;
			if ( (uint)id >= (uint)_mixes.Length || RendererMix.IsUsedIn( mix ) && RendererMix.CountBuffers( mix ) is < 0 or > VoiceChannel.MixCount )
				return false;
			_mixes[id].Update( mix, _layout.HasSplitters, _effects );
		}

		int first = 0;
		foreach ( RendererMix mix in _mixes )
		{
			mix.FirstBuffer = first;
			if ( mix.IsUsed )
				first += mix.BufferCount;
		}

		return first <= _buffers.Length;
	}

	private bool OrderMixes()
	{
		Array.Clear( _visits );
		_firstOrdered = _mixes.Length;
		bool isOrdered = true;
		for ( int i = 0; i < _mixes.Length; i++ )
			isOrdered &= OrderMix( i );
		return isOrdered || !_splitters.IsUsed;
	}

	private bool OrderMix( int id )
	{
		if ( Find( id ) is not { } mix || _visits[id] == Visit.Finished )
			return true;
		if ( _visits[id] == Visit.Started )
			return false;

		_visits[id] = Visit.Started;
		bool isOrdered = true;
		if ( mix.Target != RendererMix.NoMix )
			isOrdered = OrderMix( mix.Target );
		else
		{
			foreach ( SplitterDestination destination in _splitters.GetDestinations( mix.Splitter ) )
				isOrdered &= OrderMix( destination.MixId );
		}

		_visits[id] = Visit.Finished;
		_mixOrder[--_firstOrdered] = id;
		return isOrdered;
	}

	private RendererMix Find( int id ) => (uint)id < (uint)_mixes.Length && _mixes[id].IsUsed ? _mixes[id] : null;

	public void Mix( Span<int> target )
	{
		if ( !IsStarted )
			return;

		foreach ( float[] buffer in _buffers )
			Array.Clear( buffer );
		foreach ( RendererVoice voice in _voices )
		{
			if ( voice.Prepare( _channels ) )
				RenderVoice( voice );
		}

		_splitters.Commit();
		for ( int i = _firstOrdered; i < _mixOrder.Length; i++ )
		{
			if ( _mixOrder[i] == RendererMix.FinalId )
				continue;

			RendererMix mix = _mixes[_mixOrder[i]];
			AddTails( mix );
			mix.ApplyEffects( _effects, _buffers );
			Send( mix );
		}

		if ( Find( RendererMix.FinalId ) is { } final )
			RenderFinal( final, target );
		_frames++;
		Rendered.Signal();
	}

	private void RenderFinal( RendererMix mix, Span<int> target )
	{
		AddTails( mix );
		mix.ApplyEffects( _effects, _buffers );
		for ( int i = 0; mix.Volume != 1f && i < mix.BufferCount; i++ )
			SampleMath.Scale( _buffers[mix.FirstBuffer + i], mix.Volume );
		foreach ( RendererSink sink in _sinks )
			sink.Play( new MixBuffers( _buffers, mix.FirstBuffer ), _layout.SampleCount, target );
	}

	private void RenderVoice( RendererVoice voice )
	{
		for ( int i = 0; i < voice.ChannelCount; i++ )
		{
			VoiceChannel channel = voice.GetChannel( _channels, i );
			if ( voice.IsEnding )
			{
				MoveTails( voice, channel );
				continue;
			}

			voice.Render( channel, i, _voiceSamples );
			if ( voice.MixId == RendererMix.NoMix )
			{
				Split( voice, i, channel );
				continue;
			}

			if ( Find( voice.MixId ) is { } mix )
				Mix( _voiceSamples, channel, mix, channel.PreviousMix, channel.Mix );
			channel.CommitMix();
		}

		voice.Commit();
	}

	private void Split( RendererVoice voice, int index, VoiceChannel channel )
	{
		ReadOnlySpan<SplitterDestination> destinations = _splitters.GetDestinations( voice.Splitter );
		for ( int i = index; i < destinations.Length; i += voice.ChannelCount )
		{
			SplitterDestination destination = destinations[i];
			if ( !destination.IsConfigured || Find( destination.MixId ) is not { } mix )
				continue;

			float[] samples = _voiceSamples;
			if ( destination.HasFilters && destination.IsAudible( mix.BufferCount ) )
				samples = Filter( destination, _voiceSamples );
			Mix( samples, channel, mix, destination.PreviousMix, destination.Mix );
			destination.MarkMixed();
		}
	}

	private float[] Filter( SplitterDestination destination, float[] source )
	{
		source.CopyTo( _filtered, 0 );
		destination.Filter( _filtered );
		return _filtered;
	}

	private void Mix( float[] samples, VoiceChannel channel, RendererMix mix, float[] from, float[] to )
	{
		for ( int i = 0; i < mix.BufferCount; i++ )
		{
			if ( from[i] != 0f || to[i] != 0f )
				channel.LastSamples[i] = SampleMath.AddRamp( samples, _buffers[mix.FirstBuffer + i], from[i], to[i] );
			else if ( mix.BufferCount > RendererVoice.MaximumChannels )
				channel.LastSamples[i] = 0f;
		}
	}

	private void MoveTails( RendererVoice voice, VoiceChannel channel )
	{
		if ( voice.MixId != RendererMix.NoMix )
		{
			MoveTails( channel, Find( voice.MixId ) );
			return;
		}

		foreach ( SplitterDestination destination in _splitters.GetDestinations( voice.Splitter ) )
		{
			if ( !destination.IsConfigured || Find( destination.MixId ) is not { } mix )
				continue;

			MoveTails( channel, mix );
			destination.MarkMixed();
		}
	}

	private void MoveTails( VoiceChannel channel, RendererMix mix )
	{
		for ( int i = 0; mix != null && i < mix.BufferCount; i++ )
		{
			_tails[mix.FirstBuffer + i] += channel.LastSamples[i];
			channel.LastSamples[i] = 0f;
		}
	}

	private void AddTails( RendererMix mix )
	{
		for ( int i = mix.FirstBuffer; i < mix.FirstBuffer + mix.BufferCount; i++ )
		{
			float tail = _tails[i];
			if ( tail == 0f )
				continue;

			float[] buffer = _buffers[i];
			for ( int j = 0; j < buffer.Length; j++ )
			{
				tail = MathF.Truncate( tail * _decay );
				buffer[j] += tail;
			}

			_tails[i] = tail;
		}
	}

	private void Send( RendererMix mix )
	{
		if ( mix.Target != RendererMix.NoMix )
		{
			SendDirectly( mix );
			return;
		}

		ReadOnlySpan<SplitterDestination> destinations = _splitters.GetDestinations( mix.Splitter );
		for ( int i = 0; mix.BufferCount > 0 && i < destinations.Length; i++ )
		{
			SplitterDestination destination = destinations[i];
			if ( !destination.IsConfigured || mix.Volume == 0f || Find( destination.MixId ) is not { } target || !destination.IsAudible( target.BufferCount ) )
				continue;

			float[] source = _buffers[mix.FirstBuffer + i % mix.BufferCount];
			if ( destination.HasFilters )
				source = Filter( destination, source );
			for ( int to = 0; to < target.BufferCount; to++ )
				AddBuffer( source, target, to, mix.Volume * destination.Mix[to] );
		}
	}

	private void SendDirectly( RendererMix mix )
	{
		if ( Find( mix.Target ) is not { } target )
			return;

		for ( int from = 0; from < mix.BufferCount; from++ )
		{
			for ( int to = 0; to < target.BufferCount; to++ )
				AddBuffer( _buffers[mix.FirstBuffer + from], target, to, mix.Volume * mix.Volumes[from * VoiceChannel.MixCount + to] );
		}
	}

	private void AddBuffer( float[] source, RendererMix target, int index, float volume )
	{
		if ( volume != 0f )
			SampleMath.Add( source, _buffers[target.FirstBuffer + index], volume );
	}
}
