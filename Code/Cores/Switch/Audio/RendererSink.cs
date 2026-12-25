using System.Buffers.Binary;

namespace Emulotl.Switch;

public sealed class RendererSink( GuestMemory memory )
{
	public const int DataSize = 320;
	public const int StatusSize = 32;
	public const int SurroundInputs = 6;

	private const int DeviceType = 1;
	private const int RingType = 2;
	private const int SettingsStart = 32;
	private const int GainCount = 4;

	private readonly int[] _inputs = new int[SurroundInputs];
	private readonly float[] _gains = new float[GainCount];
	private readonly FrameUpsampler[] _upsamplers = [new(), new()];
	private readonly float[] _mixed = new float[AudioMixer.TickSamples];
	private readonly float[] _upsampled = new float[AudioMixer.TickSamples];
	private readonly SampleRingSink _ring = new( memory );
	private int _type;
	private int _inputCount;
	private bool _isUsed;

	public void Update( ReadOnlySpan<byte> data, Span<byte> status )
	{
		if ( data[0] != _type )
			_ring.Reset();
		_type = data[0];
		if ( _type == RingType )
			_ring.Update( data[SettingsStart..], data[1] != 0 );
		BinaryPrimitives.WriteInt32LittleEndian( status, _ring.LastWritten );
		UpdateDevice( data );
	}

	private void UpdateDevice( ReadOnlySpan<byte> data )
	{
		_isUsed = data[0] == DeviceType && data[1] != 0;
		if ( !_isUsed )
			return;

		_inputCount = Math.Clamp( RendererData.ReadInt32( data, 288 ), 0, SurroundInputs );
		for ( int i = 0; i < SurroundInputs; i++ )
			_inputs[i] = data[292 + i];

		if ( data[299] != 0 )
		{
			RendererData.ReadSingles( data[300..], _gains );
			return;
		}

		_gains[0] = 1f;
		_gains[1] = 0.707f;
		_gains[2] = 0.251f;
		_gains[3] = 0.707f;
	}

	public void Play( MixBuffers buffers, int sampleCount, Span<int> target )
	{
		if ( _type == RingType )
			_ring.Play( buffers, sampleCount );
		if ( !_isUsed )
			return;

		for ( int side = 0; side < Math.Min( _inputCount, 2 ); side++ )
		{
			ReadOnlySpan<float> samples = Select( buffers, side, sampleCount );
			if ( sampleCount != AudioMixer.TickSamples )
			{
				_upsamplers[side].Process( samples, _upsampled );
				samples = _upsampled;
			}

			for ( int i = 0; i < samples.Length; i++ )
				target[i * 2 + side] += (int)Math.Clamp( samples[i], short.MinValue, short.MaxValue );
		}
	}

	private ReadOnlySpan<float> Select( MixBuffers buffers, int side, int sampleCount )
	{
		ReadOnlySpan<float> front = buffers[_inputs[side]];
		if ( _inputCount < SurroundInputs )
			return front[..sampleCount];

		ReadOnlySpan<float> center = buffers[_inputs[2]];
		ReadOnlySpan<float> low = buffers[_inputs[3]];
		ReadOnlySpan<float> back = buffers[_inputs[4 + side]];
		for ( int i = 0; i < sampleCount; i++ )
			_mixed[i] = MathF.Round( _gains[3] * back[i] + _gains[2] * low[i] + _gains[1] * center[i] + _gains[0] * front[i] );
		return _mixed.AsSpan( 0, sampleCount );
	}
}
