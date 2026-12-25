using System.Buffers.Binary;

namespace Emulotl.Switch;

public sealed class LimiterEffect( GuestMemory memory ) : ChannelEffect( memory, EffectKind.Limiter, false )
{
	private const float FullScale = short.MaxValue;
	private const int MaximumDelay = 1 << 16;

	private readonly float[] _levels = new float[MaximumChannels];
	private readonly float[] _gains = new float[MaximumChannels];
	private readonly float[] _highestInputs = new float[MaximumChannels];
	private readonly float[] _lowestGains = new float[MaximumChannels];
	private readonly int[] _positions = new int[MaximumChannels];
	private float[] _delayed = [];
	private int _delayCapacity;

	protected override bool ChecksChannels => false;
	protected override int StatusOffset => 64;
	private bool KeepsResult => Settings[65] != 0;

	protected override void Create()
	{
		_delayCapacity = Math.Clamp( ReadInteger( 60 ), 1, MaximumDelay );
		_delayed = new float[_delayCapacity * MaximumChannels];
		Array.Clear( _levels );
		Array.Fill( _gains, 1f );
		Array.Clear( _positions );
	}

	protected override void Configure()
	{
	}

	protected override void ResetResult()
	{
		Array.Clear( _highestInputs );
		Array.Fill( _lowestGains, 1f );
	}

	public override void WriteResult( Span<byte> result )
	{
		for ( int i = 0; i < MaximumChannels; i++ )
		{
			BinaryPrimitives.WriteSingleLittleEndian( result[(i * sizeof( float ))..], _highestInputs[i] );
			BinaryPrimitives.WriteSingleLittleEndian( result[((MaximumChannels + i) * sizeof( float ))..], _lowestGains[i] );
		}
	}

	protected override void Render( float[][] inputs, float[][] outputs )
	{
		const int ResetOffset = 66;
		if ( KeepsResult && Settings[ResetOffset] != 0 )
			ResetResult();
		Settings[ResetOffset] = 0;
		for ( int channel = 0; channel < ChannelCount; channel++ )
			Limit( channel, inputs[channel], outputs[channel] );
	}

	private void Limit( int channel, float[] input, float[] output )
	{
		float attack = ReadFloat( 36 );
		float release = ReadFloat( 40 );
		float threshold = ReadFloat( 44 );
		float inputGain = ReadFloat( 48 );
		float outputGain = ReadFloat( 52 );
		int length = Math.Clamp( ReadInteger( 56 ), 1, _delayCapacity );
		Span<float> delayed = _delayed.AsSpan( channel * _delayCapacity, _delayCapacity );
		float level = _levels[channel];
		float gain = _gains[channel];
		float highest = 0f;
		float lowest = 1f;
		int position = _positions[channel] % length;
		for ( int i = 0; i < input.Length; i++ )
		{
			float sample = input[i] / FullScale * inputGain;
			float size = MathF.Abs( sample );
			level += (size > level ? attack : release) * (size - level);
			float target = level > threshold ? threshold / level : 1f;
			gain += (gain > target ? attack : release) * (target - gain);
			output[i] = delayed[position] * gain * outputGain * FullScale;
			delayed[position] = sample;
			position = position + 1 == length ? 0 : position + 1;
			highest = MathF.Max( highest, size );
			lowest = MathF.Min( lowest, gain );
		}

		_levels[channel] = level;
		_gains[channel] = gain;
		_positions[channel] = position;
		if ( !KeepsResult )
			return;

		_highestInputs[channel] = MathF.Max( _highestInputs[channel], highest );
		_lowestGains[channel] = MathF.Min( _lowestGains[channel], lowest );
	}
}
