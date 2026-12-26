namespace Emulotl.Switch;

public sealed class SilkDecoder
{
	private const int Margin = 2;
	private const int LongestFrame = 320 + Margin;
	private const int LongestOutput = 960;
	private const int BlendMilliseconds = 8;

	private static readonly byte[] _twoRepeatsModel = [203, 150, 0];
	private static readonly byte[] _threeRepeatsModel = [215, 195, 166, 125, 110, 82, 0];
	private static readonly byte[] _middleOnlyModel = [64, 0];
	private static readonly byte[] _threeModel = [171, 85, 0];
	private static readonly byte[] _fiveModel = [205, 154, 102, 51, 0];

	private readonly int _rate;
	private readonly int _channels;
	private readonly SilkChannel[] _states = [new(), new()];
	private readonly short[][] _signals = [new short[LongestFrame], new short[LongestFrame]];
	private readonly short[][] _tails = [new short[Margin], new short[Margin]];
	private readonly short[] _converted = new short[LongestOutput];
	private readonly int[] _predictors = new int[2];
	private readonly int[] _lastPredictors = new int[2];
	private int _lastChannels;
	private bool _isMiddleOnly;
	private bool _hasSideEcho;

	public SilkDecoder( int rate, int channels )
	{
		_rate = rate / 1000;
		_channels = channels;
	}

	public void Reset()
	{
		foreach ( SilkChannel state in _states )
			state.Reset();
		foreach ( short[] tail in _tails )
			Array.Clear( tail );
		Array.Clear( _lastPredictors );
		_lastChannels = 0;
		_isMiddleOnly = false;
	}

	public void Decode( OpusReader reader, int rate, int channels, Span<float> output )
	{
		int milliseconds = output.Length / _channels / _rate;
		int frames = Math.Max( milliseconds / 20, 1 );
		int frameSize = output.Length / frames;
		BeginPacket( reader, rate, channels, frames, milliseconds == 10 ? 2 : 4 );
		for ( int frame = 0; frame < frames; frame++ )
			DecodeFrame( reader, channels, frame, output.Slice( frame * frameSize, frameSize ) );
	}

	private void BeginPacket( OpusReader reader, int rate, int channels, int frames, int subframes )
	{
		if ( channels > _lastChannels )
			_states[1].Reset();

		_hasSideEcho = channels == 1 && _lastChannels == 2 && rate == _states[0].Rate;
		for ( int channel = 0; channel < channels; channel++ )
			_states[channel].Begin( rate, _rate, subframes );

		if ( channels == 2 && _channels == 2 && _lastChannels != 2 )
		{
			Array.Clear( _lastPredictors );
			Array.Clear( _tails[1] );
			_states[1].Resampler.CopyFrom( _states[0].Resampler );
		}

		_lastChannels = channels;
		ReadFlags( reader, channels, frames );
	}

	private void ReadFlags( OpusReader reader, int channels, int frames )
	{
		Span<bool> hasRepeats = stackalloc bool[2];
		for ( int channel = 0; channel < channels; channel++ )
		{
			for ( int frame = 0; frame < frames; frame++ )
				_states[channel].IsActive[frame] = reader.ReadFlag( 1 );
			hasRepeats[channel] = reader.ReadFlag( 1 );
		}

		for ( int channel = 0; channel < channels; channel++ )
		{
			int flags = 0;
			if ( hasRepeats[channel] )
				flags = frames == 1 ? 1 : reader.ReadSymbol( frames == 2 ? _twoRepeatsModel : _threeRepeatsModel ) + 1;
			for ( int frame = 0; frame < frames; frame++ )
				_states[channel].HasRepeat[frame] = (flags >> frame & 1) != 0;
		}

		for ( int frame = 0; frame < frames; frame++ )
		{
			for ( int channel = 0; channel < channels; channel++ )
			{
				if ( !_states[channel].HasRepeat[frame] )
					continue;

				if ( channels == 2 && channel == 0 )
				{
					ReadPredictors( reader );
					if ( !_states[1].HasRepeat[frame] )
						reader.ReadSymbol( _middleOnlyModel );
				}

				_states[channel].Skip( reader, frame );
			}
		}
	}

	private void DecodeFrame( OpusReader reader, int channels, int frame, Span<float> output )
	{
		bool isMiddleOnly = false;
		if ( channels == 2 )
		{
			ReadPredictors( reader );
			isMiddleOnly = !_states[1].IsActive[frame] && reader.ReadSymbol( _middleOnlyModel ) != 0;
			if ( _isMiddleOnly && !isMiddleOnly )
				_states[1].Restart();
		}

		int length = _states[0].Length;
		for ( int channel = 0; channel < channels; channel++ )
		{
			Span<short> signal = _signals[channel].AsSpan( Margin, length );
			if ( channel == 1 && isMiddleOnly )
			{
				signal.Clear();
				continue;
			}

			SilkCoding coding = frame == channel || frame == 0
				? SilkCoding.Independent
				: channel == 1 && _isMiddleOnly ? SilkCoding.IndependentUnscaled : SilkCoding.Conditional;
			_states[channel].Decode( reader, _states[channel].IsActive[frame], coding, signal );
		}

		_isMiddleOnly = isMiddleOnly;
		KeepTail( 0, length );
		if ( channels == 2 && _channels == 2 )
		{
			KeepTail( 1, length );
			Separate( length );
		}

		Write( channels, length, output );
	}

	private void ReadPredictors( OpusReader reader )
	{
		int joint = reader.ReadSymbol( SilkTables.StereoModel );
		Span<int> rows = [joint / 5, joint % 5];
		for ( int i = 0; i < 2; i++ )
		{
			int row = reader.ReadSymbol( _threeModel ) + 3 * rows[i];
			int step = 2 * reader.ReadSymbol( _fiveModel ) + 1;
			int low = SilkTables.StereoPredictors[row];
			_predictors[i] = low + SilkMath.MultiplyHalf( SilkTables.StereoPredictors[row + 1] - low, 6554 ) * step;
		}

		_predictors[0] -= _predictors[1];
	}

	private void KeepTail( int channel, int length )
	{
		short[] signal = _signals[channel];
		_tails[channel].CopyTo( signal, 0 );
		signal.AsSpan( length, Margin ).CopyTo( _tails[channel] );
	}

	private void Separate( int length )
	{
		(short[] middle, short[] side) = (_signals[0], _signals[1]);
		int blend = BlendMilliseconds * _states[0].Rate;
		int share = (1 << 16) / blend;
		int firstStep = SilkMath.Round( (short)(_predictors[0] - _lastPredictors[0]) * (short)share, 16 );
		int secondStep = SilkMath.Round( (short)(_predictors[1] - _lastPredictors[1]) * (short)share, 16 );
		for ( int i = 0; i < length; i++ )
		{
			bool isBlended = i < blend;
			int first = isBlended ? _lastPredictors[0] + firstStep * (i + 1) : _predictors[0];
			int second = isBlended ? _lastPredictors[1] + secondStep * (i + 1) : _predictors[1];
			int sum = middle[i] + 2 * middle[i + 1] + middle[i + 2] << 9;
			int value = (side[i + 1] << 8) + SilkMath.MultiplyHalf( sum, first ) + SilkMath.MultiplyHalf( middle[i + 1] << 11, second );
			side[i + 1] = SilkMath.Clip( SilkMath.Round( value, 8 ) );
		}

		_predictors.CopyTo( _lastPredictors, 0 );
		for ( int i = 1; i <= length; i++ )
			(middle[i], side[i]) = (SilkMath.Clip( middle[i] + side[i] ), SilkMath.Clip( middle[i] - side[i] ));
	}

	private void Write( int channels, int length, Span<float> output )
	{
		Span<short> converted = _converted.AsSpan( 0, output.Length / _channels );
		for ( int channel = 0; channel < _channels; channel++ )
		{
			if ( channel < channels )
				_states[channel].Resampler.Convert( _signals[channel].AsSpan( 1, length ), converted );
			else if ( _hasSideEcho )
				_states[1].Resampler.Convert( _signals[0].AsSpan( 1, length ), converted );

			for ( int i = 0; i < converted.Length; i++ )
				output[i * _channels + channel] = converted[i];
		}
	}
}
