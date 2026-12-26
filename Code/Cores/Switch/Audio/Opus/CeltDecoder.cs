using System.IO;
using System.Numerics;

namespace Emulotl.Switch;

public sealed class CeltDecoder
{
	private const int Bands = CeltFrame.Bands;
	private const int HistoryLength = 2048;
	private const int ShortestPeriod = 15;
	private const float Emphasis = 0.85000610f;
	private const float Quietest = -28;
	private const float IntraLeak = 4915f / 32768;

	private static readonly byte[] _trimModel = [126, 124, 119, 109, 87, 41, 19, 9, 4, 2, 0];
	private static readonly byte[] _spreadModel = [25, 23, 2, 0];
	private static readonly byte[] _smallModel = [2, 1, 0];
	private static readonly float[] _means =
	[
		6.4375f, 6.25f, 5.75f, 5.3125f, 5.0625f, 4.8125f, 4.5f, 4.375f, 4.875f, 4.6875f, 4.5625f,
		4.4375f, 4.875f, 4.625f, 4.3125f, 4.5f, 4.375f, 4.625f, 4.75f, 4.4375f, 3.75f,
	];
	private static readonly float[] _memories = [29440f / 32768, 26112f / 32768, 21248f / 32768, 16384f / 32768];
	private static readonly float[] _leaks = [30147f / 32768, 22282f / 32768, 12124f / 32768, 6554f / 32768];
	private static readonly sbyte[] _changes =
	[
		0, -1, 0, -1, 0, -1, 0, -1,
		0, -1, 0, -2, 1, 0, 1, -1,
		0, -2, 0, -3, 2, 0, 1, -1,
		0, -2, 0, -3, 3, 0, 1, -1,
	];
	private static readonly float[] _taps =
	[
		0.3066406250f, 0.2170410156f, 0.1296386719f,
		0.4638671875f, 0.2680664062f, 0,
		0.7998046875f, 0.1000976562f, 0,
	];

	private readonly record struct Echo( int Period, float Gain, int Shape );

	private readonly int _channels;
	private readonly int _divider;
	private readonly CeltFrame _frame = new();
	private readonly CeltAllocation _allocation = new();
	private readonly CeltBands _bands;
	private readonly OpusReader _ownReader = new();
	private readonly float[][] _history;
	private readonly float[] _emphasis = new float[2];
	private readonly float[] _energy = new float[2 * Bands];
	private readonly float[] _lastEnergy = new float[2 * Bands];
	private readonly float[] _olderEnergy = new float[2 * Bands];
	private readonly float[] _shapes = new float[2 * CeltFrame.MaximumLength];
	private readonly float[] _spectrum = new float[CeltFrame.MaximumLength];
	private readonly float[] _otherSpectrum = new float[CeltFrame.MaximumLength];
	private Echo _echo;
	private Echo _lastEcho;
	private uint _seed;

	public CeltDecoder( int rate, int channels )
	{
		_channels = channels;
		_divider = 48000 / rate;
		_bands = new CeltBands { IsInversionAllowed = channels == 2 };
		_history = new float[channels][];
		for ( int i = 0; i < channels; i++ )
			_history[i] = new float[HistoryLength + CeltTransform.Overlap];
		_frame.Last = Bands;
		Reset();
	}

	public void Reset()
	{
		foreach ( float[] history in _history )
			Array.Clear( history );
		Array.Clear( _emphasis );
		Array.Clear( _energy );
		Array.Fill( _lastEnergy, Quietest );
		Array.Fill( _olderEnergy, Quietest );
		_echo = default;
		_lastEcho = default;
		_seed = 0;
	}

	public void SetBands( int first, int last ) => (_frame.First, _frame.Last) = (first, last);

	public void Decode( ReadOnlySpan<byte> data, int channels, Span<float> output )
	{
		_ownReader.Begin( data );
		Decode( _ownReader, channels, output );
	}

	public void Decode( OpusReader reader, int channels, Span<float> output )
	{
		SetLength( output );
		_frame.Reader = reader;
		_frame.Channels = channels;
		if ( channels == 1 )
		{
			for ( int i = 0; i < Bands; i++ )
				_energy[i] = Math.Max( _energy[i], _energy[Bands + i] );
		}

		bool isSilent = reader.Position >= reader.Size || (reader.Position == 1 && reader.ReadFlag( 15 ));
		if ( isSilent )
			reader.SkipToEnd();

		Echo next = _frame.First == 0 && Fits( 16 ) && reader.ReadFlag( 1 ) ? ReadEcho() : default;
		_frame.IsTransient = _frame.Scale > 0 && Fits( 3 ) && reader.ReadFlag( 3 );
		ReadCoarseEnergy( Fits( 3 ) && reader.ReadFlag( 3 ) );
		ReadChanges();
		_frame.Spread = Fits( 4 ) ? (CeltSpread)reader.ReadSymbol( _spreadModel, 5 ) : CeltSpread.Normal;

		int total = ReadBoosts();
		int trim = reader.FinePosition + 48 <= total ? reader.ReadSymbol( _trimModel, 7 ) : 5;
		int bits = reader.Size * 8 - reader.FinePosition - 1;
		int collapseCost = _frame.IsTransient && _frame.Scale >= 2 && bits >= _frame.Scale + 2 << 3 ? 8 : 0;
		_allocation.Read( _frame, trim, bits - collapseCost );
		ReadFineEnergy();

		_seed = _bands.Read( _frame, _allocation, _shapes, reader.Size * 8 - collapseCost, _seed );
		bool isFilled = collapseCost > 0 && reader.ReadBits( 1 ) != 0;
		ReadFinalEnergy();
		if ( isFilled )
			FillCollapsed();
		if ( isSilent )
			_energy.AsSpan( 0, channels * Bands ).Fill( Quietest );

		Synthesize( isSilent );
		ApplyEcho( next );
		KeepEnergy();
		_seed = reader.Range;
		Write( output );
		if ( reader.Position > reader.Size )
			throw new InvalidDataException( "The frame ended too early" );
	}

	public void Conceal( Span<float> output )
	{
		SetLength( output );
		_frame.Channels = _channels;
		_frame.IsTransient = false;
		for ( int channel = 0; channel < _channels; channel++ )
		{
			for ( int band = _frame.First; band < _frame.Last; band++ )
			{
				_energy[channel * Bands + band] -= 1.5f;
				Span<float> shape = _shapes.AsSpan( channel * _frame.Length + _frame.Edge( band ), _frame.Width( band ) );
				foreach ( ref float value in shape )
				{
					_seed = CeltBands.NextRandom( _seed );
					value = (int)_seed >> 20;
				}

				CeltPulses.Normalize( shape, 1 );
			}
		}

		Synthesize( false );
		Write( output );
	}

	private void SetLength( Span<float> output )
		=> _frame.Scale = BitOperations.Log2( (uint)(output.Length / _channels * _divider / CeltFrame.ShortLength) );

	private bool Fits( int bits ) => _frame.Reader.Position + bits <= _frame.Reader.Size;

	private Echo ReadEcho()
	{
		OpusReader reader = _frame.Reader;
		int octave = reader.ReadUniform( 6 );
		int period = (16 << octave) + reader.ReadBits( 4 + octave ) - 1;
		float gain = 0.09375f * (reader.ReadBits( 3 ) + 1);
		return new Echo( period, gain, Fits( 2 ) ? reader.ReadSymbol( _smallModel, 2 ) : 0 );
	}

	private void ReadCoarseEnergy( bool isIntra )
	{
		OpusReader reader = _frame.Reader;
		ReadOnlySpan<byte> model = CeltTables.EnergyModel.AsSpan( (_frame.Scale * 2 + (isIntra ? 1 : 0)) * 42, 42 );
		float memory = isIntra ? 0 : _memories[_frame.Scale];
		float leak = isIntra ? IntraLeak : _leaks[_frame.Scale];
		Span<float> sums = stackalloc float[2];
		sums.Clear();

		for ( int band = _frame.First; band < _frame.Last; band++ )
		{
			int entry = 2 * Math.Min( band, 20 );
			for ( int channel = 0; channel < _frame.Channels; channel++ )
			{
				int step = Fits( 15 ) ? reader.ReadLaplace( model[entry] << 7, model[entry + 1] << 6 ) : ReadSmallStep();
				ref float energy = ref _energy[channel * Bands + band];
				energy = memory * Math.Max( energy, -9 ) + sums[channel] + step;
				sums[channel] += step - leak * step;
			}
		}
	}

	private int ReadSmallStep()
	{
		if ( Fits( 2 ) )
		{
			int symbol = _frame.Reader.ReadSymbol( _smallModel, 2 );
			return symbol >> 1 ^ -(symbol & 1);
		}

		return Fits( 1 ) && !_frame.Reader.ReadFlag( 1 ) ? 0 : -1;
	}

	private void ReadChanges()
	{
		OpusReader reader = _frame.Reader;
		int cost = _frame.IsTransient ? 2 : 4;
		bool hasChoice = _frame.Scale > 0 && Fits( cost + 1 );
		int spare = hasChoice ? 1 : 0;
		int value = 0;
		int any = 0;
		for ( int band = _frame.First; band < _frame.Last; band++ )
		{
			if ( Fits( cost + spare ) )
			{
				value ^= reader.ReadFlag( cost ) ? 1 : 0;
				any |= value;
			}

			_frame.Changes[band] = value;
			cost = _frame.IsTransient ? 4 : 5;
		}

		ReadOnlySpan<sbyte> table = _changes.AsSpan( _frame.Scale * 8 + (_frame.IsTransient ? 4 : 0), 4 );
		if ( hasChoice && table[any] != table[2 + any] && reader.ReadFlag( 1 ) )
			table = table[2..];
		for ( int band = _frame.First; band < _frame.Last; band++ )
			_frame.Changes[band] = table[_frame.Changes[band]];
	}

	private int ReadBoosts()
	{
		OpusReader reader = _frame.Reader;
		int total = reader.Size * 8;
		int firstCost = 6;
		for ( int band = 0; band < Bands; band++ )
		{
			int row = 2 * _frame.Scale + _frame.Channels - 1;
			_frame.Limits[band] = (CeltTables.CacheLimits[row * Bands + band] + 64) * _frame.Channels * _frame.Width( band ) >> 2;
		}

		for ( int band = _frame.First; band < _frame.Last; band++ )
		{
			int width = _frame.Channels * _frame.Width( band );
			int step = Math.Min( width * 8, Math.Max( 48, width ) );
			int cost = firstCost;
			int boost = 0;
			while ( reader.FinePosition + cost * 8 < total && boost < _frame.Limits[band] && reader.ReadFlag( cost ) )
			{
				boost += step;
				total -= step;
				cost = 1;
			}

			_frame.Boosts[band] = boost;
			if ( boost > 0 )
				firstCost = Math.Max( 2, firstCost - 1 );
		}

		return total;
	}

	private void ReadFineEnergy()
	{
		for ( int band = _frame.First; band < _frame.Last; band++ )
		{
			int bits = _allocation.FineBits[band];
			for ( int channel = 0; channel < _frame.Channels && bits > 0; channel++ )
				_energy[channel * Bands + band] += (_frame.Reader.ReadBits( bits ) + 0.5f) / (1 << bits) - 0.5f;
		}
	}

	private void ReadFinalEnergy()
	{
		OpusReader reader = _frame.Reader;
		int left = reader.Size - reader.Position;
		for ( int pass = 0; pass < 2; pass++ )
		{
			for ( int band = _frame.First; band < _frame.Last && left >= _frame.Channels; band++ )
			{
				int bits = _allocation.FineBits[band];
				if ( bits >= 8 || _allocation.IsFineLate[band] != (pass == 1) )
					continue;

				for ( int channel = 0; channel < _frame.Channels; channel++ )
					_energy[channel * Bands + band] += (reader.ReadBits( 1 ) - 0.5f) / (2 << bits);
				left -= _frame.Channels;
			}
		}
	}

	private void FillCollapsed()
	{
		int blocks = 1 << _frame.Scale;
		for ( int band = _frame.First; band < _frame.Last; band++ )
		{
			int width = _frame.Width( band );
			int depth = (1 + _allocation.Shapes[band]) / (width >> _frame.Scale) >> _frame.Scale;
			float limit = 0.5f * Power( -0.125f * depth );
			for ( int channel = 0; channel < _frame.Channels; channel++ )
			{
				int mask = _frame.Masks[band * _frame.Channels + channel];
				if ( mask == (1 << blocks) - 1 )
					continue;

				float rise = Math.Max( 0, _energy[channel * Bands + band] - QuietestBefore( channel, band ) );
				float level = 2 * Power( -rise ) * (_frame.Scale == 3 ? 1.41421356f : 1);
				level = Math.Min( limit, level ) / MathF.Sqrt( width );
				Span<float> shape = _shapes.AsSpan( channel * _frame.Length + _frame.Edge( band ), width );
				for ( int block = 0; block < blocks; block++ )
				{
					if ( (mask & 1 << block) == 0 )
						FillBlock( shape, block, blocks, level );
				}

				CeltPulses.Normalize( shape, 1 );
			}
		}
	}

	private float QuietestBefore( int channel, int band )
	{
		int index = channel * Bands + band;
		(float last, float older) = (_lastEnergy[index], _olderEnergy[index]);
		if ( _frame.Channels == 1 )
			(last, older) = (Math.Max( last, _lastEnergy[Bands + band] ), Math.Max( older, _olderEnergy[Bands + band] ));
		return Math.Min( last, older );
	}

	private void FillBlock( Span<float> shape, int block, int blocks, float level )
	{
		for ( int i = block; i < shape.Length; i += blocks )
		{
			_seed = CeltBands.NextRandom( _seed );
			shape[i] = (_seed & 0x8000) != 0 ? level : -level;
		}
	}

	private static float Power( float exponent ) => MathF.Exp( 0.69314718f * exponent );

	private void Synthesize( bool isSilent )
	{
		int length = _frame.Length;
		foreach ( float[] history in _history )
			Array.Copy( history, length, history, 0, HistoryLength - length + CeltTransform.Overlap / 2 );

		Scale( 0, _spectrum, isSilent );
		if ( _frame.Channels == 1 )
		{
			foreach ( float[] history in _history )
				Invert( _spectrum, history );
			return;
		}

		Scale( 1, _otherSpectrum, isSilent );
		if ( _channels == 1 )
		{
			for ( int i = 0; i < length; i++ )
				_spectrum[i] = 0.5f * (_spectrum[i] + _otherSpectrum[i]);
		}
		else
		{
			Invert( _otherSpectrum, _history[1] );
		}

		Invert( _spectrum, _history[0] );
	}

	private void Scale( int channel, float[] spectrum, bool isSilent )
	{
		Array.Clear( spectrum );
		if ( isSilent )
			return;

		int end = Math.Min( _frame.Edge( _frame.Last ), _frame.Length / _divider );
		for ( int band = _frame.First; band < _frame.Last; band++ )
		{
			float gain = Power( Math.Min( 32, _energy[channel * Bands + band] + _means[band] ) );
			int last = Math.Min( end, _frame.Edge( band + 1 ) );
			for ( int i = _frame.Edge( band ); i < last; i++ )
				spectrum[i] = _shapes[channel * _frame.Length + i] * gain;
		}
	}

	private void Invert( float[] spectrum, float[] history )
	{
		int blocks = _frame.Blocks;
		int shift = _frame.IsTransient ? 3 : 3 - _frame.Scale;
		int size = _frame.Length / blocks;
		for ( int block = 0; block < blocks; block++ )
			CeltTransform.Invert( spectrum.AsSpan( block ), blocks, history.AsSpan( HistoryLength - _frame.Length + block * size ), shift );
	}

	private void ApplyEcho( Echo next )
	{
		int start = HistoryLength - _frame.Length;
		int middle = start + CeltFrame.ShortLength;
		foreach ( float[] history in _history )
		{
			ApplyEcho( history, start, CeltFrame.ShortLength, _lastEcho, _echo );
			if ( _frame.Scale > 0 )
				ApplyEcho( history, middle, HistoryLength - middle, _echo, next );
		}

		_lastEcho = _frame.Scale > 0 ? next : _echo;
		_echo = next;
	}

	private static void ApplyEcho( float[] signal, int start, int count, Echo from, Echo to )
	{
		if ( from.Gain == 0 && to.Gain == 0 )
			return;

		int fade = from == to ? 0 : CeltTransform.Overlap;
		for ( int i = 0; i < fade; i++ )
		{
			float weight = CeltTransform.Window[i] * CeltTransform.Window[i];
			signal[start + i] += (1 - weight) * Filter( signal, start + i, from ) + weight * Filter( signal, start + i, to );
		}

		if ( to.Gain == 0 )
			return;

		for ( int i = start + fade; i < start + count; i++ )
			signal[i] += Filter( signal, i, to );
	}

	private static float Filter( float[] signal, int index, Echo echo )
	{
		int center = index - Math.Max( echo.Period, ShortestPeriod );
		int taps = echo.Shape * 3;
		return echo.Gain * (_taps[taps] * signal[center]
			+ _taps[taps + 1] * (signal[center - 1] + signal[center + 1])
			+ _taps[taps + 2] * (signal[center - 2] + signal[center + 2]));
	}

	private void KeepEnergy()
	{
		if ( _frame.Channels == 1 )
			Array.Copy( _energy, 0, _energy, Bands, Bands );

		if ( _frame.IsTransient )
		{
			for ( int i = 0; i < 2 * Bands; i++ )
				_lastEnergy[i] = Math.Min( _lastEnergy[i], _energy[i] );
		}
		else
		{
			Array.Copy( _lastEnergy, _olderEnergy, 2 * Bands );
			Array.Copy( _energy, _lastEnergy, 2 * Bands );
		}

		for ( int i = 0; i < 2 * Bands; i++ )
		{
			int band = i % Bands;
			if ( band >= _frame.First && band < _frame.Last )
				continue;

			_energy[i] = 0;
			_lastEnergy[i] = Quietest;
			_olderEnergy[i] = Quietest;
		}
	}

	private void Write( Span<float> output )
	{
		int length = _frame.Length;
		for ( int channel = 0; channel < _channels; channel++ )
		{
			ReadOnlySpan<float> signal = _history[channel].AsSpan( HistoryLength - length, length );
			float memory = _emphasis[channel];
			for ( int i = 0; i < length; i++ )
			{
				float value = signal[i] + memory;
				memory = Emphasis * value;
				if ( i % _divider == 0 )
					output[i / _divider * _channels + channel] = value;
			}

			_emphasis[channel] = memory;
		}
	}
}
