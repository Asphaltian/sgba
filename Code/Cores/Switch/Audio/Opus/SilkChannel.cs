namespace Emulotl.Switch;

public enum SilkSignal
{
	Inactive,
	Unvoiced,
	Voiced,
}

public enum SilkCoding
{
	Independent,
	IndependentUnscaled,
	Conditional,
}

public sealed class SilkChannel
{
	private const int MaximumLength = 320;
	private const int MaximumSubframes = 4;
	private const int Taps = 5;
	private const int GainLevels = 64;

	private static readonly byte[] _activeModel = [232, 158, 10, 0];
	private static readonly byte[] _inactiveModel = [230, 0];
	private static readonly byte[] _blendModel = [243, 221, 192, 181, 0];
	private static readonly byte[] _scaleModel = [128, 64, 0];
	private static readonly byte[] _fourModel = [192, 128, 64, 0];
	private static readonly byte[] _sixModel = [213, 171, 128, 85, 43, 0];
	private static readonly byte[] _eightModel = [224, 192, 160, 128, 96, 64, 32, 0];
	private static readonly short[] _scales = [15565, 12288, 8192];
	private static readonly byte[] _offsets = [100, 240, 32, 100];
	private static readonly byte[][] _tapModels = [SilkTables.LongTermModel0, SilkTables.LongTermModel1, SilkTables.LongTermModel2];
	private static readonly sbyte[][] _tapTables = [SilkTables.LongTermFilters0, SilkTables.LongTermFilters1, SilkTables.LongTermFilters2];

	public readonly SilkResampler Resampler = new();
	public readonly bool[] IsActive = new bool[3];
	public readonly bool[] HasRepeat = new bool[3];

	private readonly short[] _history = new short[MaximumLength + MaximumLength / 2];
	private readonly int[] _shortState = new int[SilkFilter.MaximumOrder];
	private readonly short[] _lastLines = new short[SilkFilter.MaximumOrder];
	private readonly short[] _lines = new short[SilkFilter.MaximumOrder];
	private readonly short[][] _filters = [new short[SilkFilter.MaximumOrder], new short[SilkFilter.MaximumOrder]];
	private readonly short[] _pulses = new short[MaximumLength];
	private readonly short[] _whitened = new short[MaximumLength];
	private readonly int[] _longState = new int[2 * MaximumLength];
	private readonly int[] _signal = new int[SilkFilter.MaximumOrder + MaximumLength / MaximumSubframes];
	private readonly int[] _gainSteps = new int[MaximumSubframes];
	private readonly int[] _gains = new int[MaximumSubframes];
	private readonly int[] _lags = new int[MaximumSubframes];
	private readonly int[] _taps = new int[MaximumSubframes * Taps];

	private SilkCodebook _codebook;
	private int _subframes;
	private int _subframeLength;
	private int _historyLength;
	private int _gainLevel;
	private int _lastGain;
	private int _lastLag;
	private int _longScale;
	private int _blend;
	private int _offset;
	private int _seed;
	private bool _isFresh;
	private SilkSignal _signalType;
	private SilkSignal _lastSignalType;

	public int Rate { get; private set; }
	public int Length => _subframes * _subframeLength;

	public SilkChannel() => Reset();

	public void Reset()
	{
		Rate = 0;
		_lastGain = 1 << 16;
		Resampler.Reset();
	}

	public void Restart()
	{
		Array.Clear( _history );
		Array.Clear( _shortState );
		_gainLevel = 10;
		_isFresh = true;
	}

	public void Begin( int rate, int outputRate, int subframes )
	{
		_subframes = subframes;
		_subframeLength = 5 * rate;
		Resampler.Begin( rate, outputRate );
		if ( Rate == rate )
			return;

		Rate = rate;
		_historyLength = 20 * rate;
		_codebook = rate == 16 ? SilkCodebook.Wide : SilkCodebook.Narrow;
		Restart();
	}

	public void Skip( OpusReader reader, int frame )
	{
		ReadParameters( reader, true, frame > 0 && HasRepeat[frame - 1] ? SilkCoding.Conditional : SilkCoding.Independent );
		SilkPulses.Read( reader, _pulses, Length, _signalType, _offset );
	}

	public void Decode( OpusReader reader, bool isActive, SilkCoding coding, Span<short> output )
	{
		ReadParameters( reader, isActive, coding );
		SilkPulses.Read( reader, _pulses, Length, _signalType, _offset );
		SetGains( coding == SilkCoding.Conditional );
		SetFilters();
		Synthesize( output );

		int kept = _historyLength - Length;
		_history.AsSpan( Length, kept ).CopyTo( _history );
		output[..Length].CopyTo( _history.AsSpan( kept ) );
		_isFresh = false;
	}

	private void ReadParameters( OpusReader reader, bool isActive, SilkCoding coding )
	{
		int type = isActive ? reader.ReadSymbol( _activeModel ) + 2 : reader.ReadSymbol( _inactiveModel );
		_signalType = (SilkSignal)(type >> 1);
		_offset = type & 1;

		_gainSteps[0] = coding == SilkCoding.Conditional
			? reader.ReadSymbol( SilkTables.GainDeltaModel )
			: reader.ReadSymbol( SilkTables.GainModel.AsSpan( (int)_signalType * 8, 8 ) ) * 8 + reader.ReadSymbol( _eightModel );
		for ( int i = 1; i < _subframes; i++ )
			_gainSteps[i] = reader.ReadSymbol( SilkTables.GainDeltaModel );

		_codebook.Read( reader, _signalType == SilkSignal.Voiced, _lines );
		_blend = _subframes == MaximumSubframes ? reader.ReadSymbol( _blendModel ) : 4;

		if ( _signalType == SilkSignal.Voiced )
			ReadPitch( reader, coding );
		_lastSignalType = _signalType;
		_seed = reader.ReadSymbol( _fourModel );
	}

	private void ReadPitch( OpusReader reader, SilkCoding coding )
	{
		int change = coding == SilkCoding.Conditional && _lastSignalType == SilkSignal.Voiced ? reader.ReadSymbol( SilkTables.LagDeltaModel ) : 0;
		if ( change > 0 )
		{
			_lastLag += change - 9;
		}
		else
		{
			byte[] lowModel = Rate == 16 ? _eightModel : Rate == 12 ? _sixModel : _fourModel;
			_lastLag = reader.ReadSymbol( SilkTables.LagModel ) * (Rate / 2) + reader.ReadSymbol( lowModel );
		}

		ReadContour( reader );

		int set = reader.ReadSymbol( SilkTables.LongTermModel );
		for ( int i = 0; i < _subframes; i++ )
		{
			int row = reader.ReadSymbol( _tapModels[set] ) * Taps;
			for ( int j = 0; j < Taps; j++ )
				_taps[i * Taps + j] = _tapTables[set][row + j] << 7;
		}

		_longScale = _scales[coding == SilkCoding.Independent ? reader.ReadSymbol( _scaleModel ) : 0];
	}

	private void ReadContour( OpusReader reader )
	{
		(byte[] model, sbyte[] contours) = (Rate == 8, _subframes == MaximumSubframes) switch
		{
			(true, true) => (SilkTables.NarrowContourModel, SilkTables.NarrowContours),
			(true, false) => (SilkTables.NarrowShortContourModel, SilkTables.NarrowShortContours),
			(false, true) => (SilkTables.ContourModel, SilkTables.Contours),
			(false, false) => (SilkTables.ShortContourModel, SilkTables.ShortContours),
		};

		int contour = reader.ReadSymbol( model );
		for ( int i = 0; i < _subframes; i++ )
			_lags[i] = Math.Clamp( 2 * Rate + _lastLag + contours[i * model.Length + contour], 2 * Rate, 18 * Rate );
	}

	private void SetGains( bool isConditional )
	{
		for ( int i = 0; i < _subframes; i++ )
		{
			if ( i == 0 && !isConditional )
			{
				_gainLevel = Math.Max( _gainSteps[0], _gainLevel - 16 );
			}
			else
			{
				int step = _gainSteps[i] - 4;
				int limit = 2 * 36 - GainLevels + _gainLevel;
				_gainLevel += step > limit ? 2 * step - limit : step;
			}

			_gainLevel = Math.Clamp( _gainLevel, 0, GainLevels - 1 );
			_gains[i] = SilkMath.FromLogarithm( Math.Min( SilkMath.Multiply( 1907825, _gainLevel ) + 2090, 3967 ) );
		}
	}

	private void SetFilters()
	{
		ReadOnlySpan<short> lines = _lines.AsSpan( 0, _codebook.Order );
		SilkFilter.FromLines( _filters[1], lines );
		if ( _isFresh )
			_blend = 4;

		if ( _blend == 4 )
		{
			_filters[1].CopyTo( _filters[0], 0 );
		}
		else
		{
			for ( int i = 0; i < lines.Length; i++ )
				_lastLines[i] += (short)(_blend * (lines[i] - _lastLines[i]) >> 2);
			SilkFilter.FromLines( _filters[0], _lastLines.AsSpan( 0, lines.Length ) );
		}

		lines.CopyTo( _lastLines );
	}

	private void Synthesize( Span<short> output )
	{
		Span<int> excitation = stackalloc int[Length];
		Excite( excitation );
		_shortState.CopyTo( _signal, 0 );

		int position = _historyLength;
		for ( int i = 0; i < _subframes; i++ )
		{
			int gain = _gains[i];
			int change = 1 << 16;
			if ( gain != _lastGain )
			{
				change = SilkMath.Divide( _lastGain, gain, 16 );
				for ( int j = 0; j < SilkFilter.MaximumOrder; j++ )
					_signal[j] = SilkMath.Multiply( change, _signal[j] );
				_lastGain = gain;
			}

			Span<int> part = excitation.Slice( i * _subframeLength, _subframeLength );
			if ( _signalType == SilkSignal.Voiced )
			{
				PrepareLongTerm( i, position, change, output );
				AddLongTerm( part, position, _lags[i], _taps.AsSpan( i * Taps, Taps ) );
			}

			position += _subframeLength;
			AddShortTerm( part, output.Slice( i * _subframeLength, _subframeLength ), _filters[i >> 1].AsSpan( 0, _codebook.Order ), gain >> 6 );
			_signal.AsSpan( _subframeLength, SilkFilter.MaximumOrder ).CopyTo( _signal );
		}

		_signal.AsSpan( 0, SilkFilter.MaximumOrder ).CopyTo( _shortState );
	}

	private void Excite( Span<int> excitation )
	{
		int offset = _offsets[(_signalType == SilkSignal.Voiced ? 2 : 0) + _offset] << 4;
		int seed = _seed;
		for ( int i = 0; i < excitation.Length; i++ )
		{
			seed = seed * 196314165 + 907633515;
			int value = (_pulses[i] << 14) - Math.Sign( _pulses[i] ) * (80 << 4) + offset;
			excitation[i] = seed < 0 ? -value : value;
			seed += _pulses[i];
		}
	}

	private void PrepareLongTerm( int subframe, int position, int change, ReadOnlySpan<short> output )
	{
		int count = _lags[subframe] + Taps / 2;
		if ( subframe == 0 || (subframe == 2 && _blend < 4) )
		{
			if ( subframe == 2 )
				output[..(2 * _subframeLength)].CopyTo( _history.AsSpan( _historyLength ) );

			int order = _codebook.Order;
			int start = _historyLength - count - order;
			Whiten( start, subframe * _subframeLength, _filters[subframe >> 1].AsSpan( 0, order ) );

			int scale = SilkMath.Invert( _gains[subframe], 47 );
			if ( subframe == 0 )
				scale = SilkMath.MultiplyHalf( scale, _longScale ) << 2;
			for ( int i = 1; i <= count; i++ )
				_longState[position - i] = SilkMath.MultiplyHalf( scale, _whitened[_historyLength - i] );
		}
		else if ( change != 1 << 16 )
		{
			for ( int i = 1; i <= count; i++ )
				_longState[position - i] = SilkMath.Multiply( change, _longState[position - i] );
		}
	}

	private void Whiten( int start, int offset, ReadOnlySpan<short> filter )
	{
		for ( int i = start + filter.Length; i < _historyLength; i++ )
		{
			int index = i + offset;
			int sum = _history[index] << 12;
			for ( int j = 0; j < filter.Length; j++ )
				sum -= _history[index - 1 - j] * filter[j];
			_whitened[i] = SilkMath.Clip( SilkMath.Round( sum, 12 ) );
		}
	}

	private void AddLongTerm( Span<int> excitation, int position, int lag, ReadOnlySpan<int> taps )
	{
		for ( int i = 0; i < excitation.Length; i++ )
		{
			int source = position + i - lag + Taps / 2;
			int sum = 2;
			for ( int j = 0; j < Taps; j++ )
				sum += SilkMath.MultiplyHalf( _longState[source - j], taps[j] );

			excitation[i] += sum << 1;
			_longState[position + i] = excitation[i] << 1;
		}
	}

	private void AddShortTerm( ReadOnlySpan<int> excitation, Span<short> output, ReadOnlySpan<short> filter, int gain )
	{
		for ( int i = 0; i < excitation.Length; i++ )
		{
			int index = SilkFilter.MaximumOrder + i;
			int sum = filter.Length >> 1;
			for ( int j = 0; j < filter.Length; j++ )
				sum += SilkMath.MultiplyHalf( _signal[index - 1 - j], filter[j] );

			_signal[index] = SilkMath.Clip( (long)excitation[i] + SilkMath.Clip( (long)sum << 4 ) );
			output[i] = SilkMath.Clip( SilkMath.Round( SilkMath.Multiply( _signal[index], gain ), 8 ) );
		}
	}
}
