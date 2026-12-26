using System.IO;

namespace Emulotl.Switch;

public sealed class OpusStream
{
	private const int FirstHybridBand = 17;
	private const int LongestFrame = 2880;

	private static readonly byte[] _lastBands = [13, 17, 17, 19, 21];
	private static readonly byte[] _silence = [0xFF, 0xFF];

	private readonly int _rate;
	private readonly OpusReader _reader = new();
	private readonly OpusPacket _packet = new();
	private readonly SilkDecoder _silk;
	private readonly CeltDecoder _celt;
	private readonly float[] _voice;
	private readonly float[] _joint;
	private readonly int _fade;
	private OpusMode _lastMode;
	private bool _endedJoined;

	public OpusStream( int rate, int channels )
	{
		_rate = rate;
		Channels = channels;
		_silk = new SilkDecoder( rate, channels );
		_celt = new CeltDecoder( rate, channels );
		_voice = new float[LongestFrame / (48000 / rate) * channels];
		_fade = rate / 400 * channels;
		_joint = new float[2 * _fade];
	}

	public int Channels { get; }

	public void Reset()
	{
		_silk.Reset();
		_celt.Reset();
		_lastMode = OpusMode.None;
		_endedJoined = false;
	}

	public int Decode( ReadOnlySpan<byte> data, bool isDelimited, Span<float> output )
	{
		_packet.Read( data, isDelimited );
		int size = _packet.FrameLength / (48000 / _rate) * Channels;
		if ( size * _packet.Count > output.Length )
			throw new InvalidDataException( "The packet is too long" );

		int position = _packet.Start;
		foreach ( int length in _packet.Sizes )
		{
			DecodeFrame( data.Slice( position, length ), output[..size] );
			output = output[size..];
			position += length;
		}

		return _packet.Length;
	}

	private void DecodeFrame( ReadOnlySpan<byte> data, Span<float> output )
	{
		if ( data.Length <= 1 )
		{
			Conceal( output );
			return;
		}

		OpusMode mode = _packet.Mode;
		_reader.Begin( data );
		output.Clear();
		if ( mode != OpusMode.Celt )
			DecodeVoice( output.Length );

		bool isStart = false;
		ReadOnlySpan<byte> joint = mode != OpusMode.Celt ? ReadJoint( data, out isStart ) : default;
		bool isFaded = joint.IsEmpty && mode != OpusMode.Celt && _lastMode == OpusMode.Celt;
		if ( isFaded )
			_celt.Conceal( _joint );

		int last = _lastBands[_packet.Bandwidth];
		if ( isStart )
			DecodeJoint( joint, last );

		if ( mode != OpusMode.Silk )
			DecodeMusic( mode, last, output );
		else if ( _lastMode == OpusMode.Hybrid && !(isStart && _endedJoined) )
			FinishMusic( last, output );
		if ( mode != OpusMode.Celt )
			AddVoice( output );

		if ( !joint.IsEmpty && !isStart )
		{
			_celt.Reset();
			DecodeJoint( joint, last );
			Fade( output[^_fade..], _joint.AsSpan( _fade ), output[^_fade..] );
		}
		else if ( isStart || isFaded )
		{
			_joint.AsSpan( 0, _fade ).CopyTo( output );
			Fade( _joint.AsSpan( _fade ), output.Slice( _fade, _fade ), output.Slice( _fade, _fade ) );
		}

		_lastMode = mode;
		_endedJoined = !joint.IsEmpty && !isStart;
	}

	private void DecodeVoice( int size )
	{
		if ( _lastMode == OpusMode.Celt )
			_silk.Reset();

		int rate = _packet.Mode == OpusMode.Hybrid ? 16 : 8 + 4 * Math.Min( _packet.Bandwidth, 2 );
		_silk.Decode( _reader, rate, _packet.Channels, _voice.AsSpan( 0, size ) );
	}

	private void AddVoice( Span<float> output )
	{
		for ( int i = 0; i < output.Length; i++ )
			output[i] += _voice[i];
	}

	private void DecodeMusic( OpusMode mode, int last, Span<float> output )
	{
		if ( mode != _lastMode && _lastMode != OpusMode.None && !_endedJoined )
			_celt.Reset();

		_celt.SetBands( mode == OpusMode.Hybrid ? FirstHybridBand : 0, last );
		_celt.Decode( _reader, _packet.Channels, output );
	}

	private void FinishMusic( int last, Span<float> output )
	{
		_celt.SetBands( 0, last );
		_celt.Decode( _silence, _packet.Channels, output[.._fade] );
	}

	private ReadOnlySpan<byte> ReadJoint( ReadOnlySpan<byte> data, out bool isStart )
	{
		isStart = false;
		bool isHybrid = _packet.Mode == OpusMode.Hybrid;
		if ( _reader.Position + 17 + (isHybrid ? 20 : 0) > _reader.Size || (isHybrid && !_reader.ReadFlag( 12 )) )
			return default;

		isStart = _reader.ReadFlag( 1 );
		int length = isHybrid ? _reader.ReadUniform( 256 ) + 2 : data.Length - (_reader.Position + 7 >> 3);
		if ( (data.Length - length) * 8 < _reader.Position )
		{
			isStart = false;
			return default;
		}

		_reader.Trim( length );
		return data[^length..];
	}

	private void DecodeJoint( ReadOnlySpan<byte> data, int last )
	{
		_celt.SetBands( 0, last );
		_celt.Decode( data, _packet.Channels, _joint );
	}

	private void Conceal( Span<float> output )
	{
		if ( _lastMode is not (OpusMode.Celt or OpusMode.Hybrid) )
		{
			output.Clear();
			return;
		}

		int size = Math.Min( output.Length, _rate / 50 * Channels );
		for ( ; !output.IsEmpty; output = output[size..] )
			_celt.Conceal( output[..size] );
	}

	private void Fade( ReadOnlySpan<float> from, ReadOnlySpan<float> to, Span<float> output )
	{
		int step = 48000 / _rate;
		for ( int i = 0; i < output.Length; i++ )
		{
			float weight = CeltTransform.Window[i / Channels * step];
			weight *= weight;
			output[i] = weight * to[i] + (1 - weight) * from[i];
		}
	}
}
