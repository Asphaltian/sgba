namespace Emulotl.Switch;

public sealed class OpusDecoder
{
	private const int Silent = 255;
	private const int LongestPacket = 5760;

	private readonly int _divider;
	private readonly int _stereoStreams;
	private readonly byte[] _mapping;
	private readonly OpusStream[] _streams;
	private readonly float[] _samples;

	public OpusDecoder( int rate, int channels, int streams, int stereoStreams, byte[] mapping )
	{
		_divider = 48000 / rate;
		_stereoStreams = stereoStreams;
		_mapping = mapping;
		Channels = channels;
		_streams = new OpusStream[streams];
		for ( int i = 0; i < streams; i++ )
			_streams[i] = new OpusStream( rate, i < stereoStreams ? 2 : 1 );
		_samples = new float[LongestPacket / _divider * 2];
	}

	public int Channels { get; }

	public int CountSamples( ReadOnlySpan<byte> packet ) => OpusPacket.CountSamples( packet ) / _divider;

	public void Reset()
	{
		foreach ( OpusStream stream in _streams )
			stream.Reset();
	}

	public void Decode( ReadOnlySpan<byte> packet, Span<short> target, int count )
	{
		target[..(count * Channels)].Clear();
		int first = 0;
		for ( int i = 0; i < _streams.Length; i++ )
		{
			OpusStream stream = _streams[i];
			packet = packet[stream.Decode( packet, i < _streams.Length - 1, _samples.AsSpan( 0, count * stream.Channels ) )..];
			for ( int channel = 0; channel < Channels; channel++ )
			{
				int side = _mapping[channel] - first;
				if ( _mapping[channel] != Silent && side >= 0 && side < stream.Channels )
					Write( target[channel..], side, stream.Channels, count );
			}

			first += stream.Channels;
		}
	}

	private void Write( Span<short> target, int side, int channels, int count )
	{
		for ( int i = 0; i < count; i++ )
			target[i * Channels] = (short)Math.Clamp( MathF.Round( _samples[i * channels + side] ), short.MinValue, short.MaxValue );
	}
}
