using System.Buffers.Binary;

namespace Emulotl.Switch;

public sealed class CompressorEffect( GuestMemory memory ) : ChannelEffect( memory, EffectKind.Compressor, false )
{
	private const float SampleUnit = 1f / 32768f;
	private const float Silence = 1e-10f;
	private const float SilenceDecibels = -100f;
	private const float KneeHalf = 1.5f;

	private readonly float[] _lastInputs = new float[MaximumChannels];
	private float _highestMean;
	private float _lowestGain;
	private float _mean;
	private float _target;
	private float _gain;
	private float _speed;
	private float _outputGain;
	private float _kneeSlope;

	protected override bool UsesMemory => false;
	protected override bool ChecksChannels => false;
	protected override int StatusOffset => 52;
	private bool KeepsResult => Settings[54] != 0;
	private float Threshold => ReadFloat( 20 );
	private float Slope => 1f / ReadFloat( 24 );

	protected override void Create()
	{
		_mean = 0f;
		_target = 1f;
		_gain = 1f;
	}

	protected override void Configure()
	{
		const int MakeupOffset = 53;
		float makeup = Settings[MakeupOffset] != 0 ? Threshold * 0.5f * (Slope - 1f) - 3f : 0f;
		_speed = ReadFloat( 40 );
		_kneeSlope = (1f - Slope) / MaximumChannels;
		_outputGain = SampleMath.DecibelsToGain( ReadFloat( 48 ) + makeup );
	}

	protected override void ResetResult()
	{
		_highestMean = 0f;
		_lowestGain = 1f;
		Array.Clear( _lastInputs );
	}

	public override void WriteResult( Span<byte> result )
	{
		BinaryPrimitives.WriteSingleLittleEndian( result, _highestMean );
		BinaryPrimitives.WriteSingleLittleEndian( result[sizeof( float )..], _lowestGain );
		for ( int i = 0; i < MaximumChannels; i++ )
			BinaryPrimitives.WriteSingleLittleEndian( result[((2 + i) * sizeof( float ))..], _lastInputs[i] );
	}

	protected override void Render( float[][] inputs, float[][] outputs )
	{
		const int ResetOffset = 55;
		if ( KeepsResult && Settings[ResetOffset] != 0 )
			ResetResult();
		Settings[ResetOffset] = 0;

		int channels = ChannelCount;
		float smoothing = ReadFloat( 36 );
		int length = inputs[0].Length;
		for ( int i = 0; i < length; i++ )
		{
			float mean = 0f;
			for ( int channel = 0; channel < channels; channel++ )
			{
				float sample = inputs[channel][i] * SampleUnit;
				mean += sample * sample;
				if ( KeepsResult )
					_lastInputs[channel] = MathF.Abs( sample );
			}

			mean /= channels;
			_mean += smoothing * (mean - _mean);
			Follow( FindGain( _mean ) );
			float gain = _gain * _outputGain;
			for ( int channel = 0; channel < channels; channel++ )
				outputs[channel][i] = inputs[channel][i] * gain;
			if ( !KeepsResult )
				continue;

			_lowestGain = MathF.Min( _lowestGain, gain );
			_highestMean = MathF.Max( _highestMean, mean );
		}
	}

	private float FindGain( float mean )
	{
		float level = mean < Silence ? SilenceDecibels : MathF.Log10( mean ) * 10f;
		float over = level - (Threshold - KneeHalf);
		if ( !(over >= 0f) )
			return 1f;

		return SampleMath.DecibelsToGain( level >= Threshold + KneeHalf ? (Slope - 1f) * (level - Threshold) : over * over * -_kneeSlope );
	}

	private void Follow( float target )
	{
		const float Step = 0.08f;
		const float Settled = 0.001f;
		float drop = _target - target;
		if ( drop > Step )
			_speed = ReadFloat( 40 );
		else if ( drop < -Step )
			_speed = ReadFloat( 44 );

		if ( MathF.Abs( drop ) > Step || MathF.Abs( _gain - target ) < Settled )
			_target = target;
		_gain += _speed * (target - _gain);
	}
}
