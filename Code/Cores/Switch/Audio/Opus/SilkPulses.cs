namespace Emulotl.Switch;

public static class SilkPulses
{
	private const int BlockLength = 16;
	private const int MostPulses = 16;
	private const int CountValues = 18;
	private const int RateValues = 9;

	private static readonly byte[] _lowBitModel = [120, 0];
	private static readonly byte[][] _shellModels = [SilkTables.ShellModel0, SilkTables.ShellModel1, SilkTables.ShellModel2, SilkTables.ShellModel3];

	public static void Read( OpusReader reader, Span<short> pulses, int frameLength, SilkSignal signal, int offset )
	{
		int blocks = (frameLength + BlockLength - 1) / BlockLength;
		Span<int> counts = stackalloc int[blocks];
		Span<int> lowBits = stackalloc int[blocks];
		int rate = reader.ReadSymbol( SilkTables.RateModel.AsSpan( signal == SilkSignal.Voiced ? RateValues : 0, RateValues ) );
		for ( int i = 0; i < blocks; i++ )
		{
			lowBits[i] = 0;
			counts[i] = reader.ReadSymbol( SilkTables.PulseCountModel.AsSpan( rate * CountValues, CountValues ) );
			while ( counts[i] > MostPulses )
			{
				lowBits[i]++;
				counts[i] = reader.ReadSymbol( SilkTables.PulseCountModel.AsSpan( RateValues * CountValues + (lowBits[i] == 10 ? 1 : 0) ) );
			}
		}

		for ( int i = 0; i < blocks; i++ )
			Divide( reader, pulses.Slice( i * BlockLength, BlockLength ), counts[i], 3 );

		for ( int i = 0; i < blocks; i++ )
		{
			for ( int j = 0; j < BlockLength && lowBits[i] > 0; j++ )
			{
				ref short pulse = ref pulses[i * BlockLength + j];
				for ( int bit = 0; bit < lowBits[i]; bit++ )
					pulse = (short)(pulse << 1 | reader.ReadSymbol( _lowBitModel ));
			}
		}

		Span<byte> signModel = stackalloc byte[2];
		signModel[1] = 0;
		for ( int i = 0; i < blocks; i++ )
		{
			if ( counts[i] == 0 && lowBits[i] == 0 )
				continue;

			signModel[0] = SilkTables.SignModel[(offset + 2 * (int)signal) * 7 + Math.Min( counts[i], 6 )];
			foreach ( ref short pulse in pulses.Slice( i * BlockLength, BlockLength ) )
			{
				if ( pulse > 0 && reader.ReadSymbol( signModel ) == 0 )
					pulse = (short)-pulse;
			}
		}
	}

	private static void Divide( OpusReader reader, Span<short> pulses, int count, int level )
	{
		if ( count == 0 )
		{
			pulses.Clear();
			return;
		}

		if ( level < 0 )
		{
			pulses[0] = (short)count;
			return;
		}

		int first = reader.ReadSymbol( _shellModels[level].AsSpan( SilkTables.ShellOffsets[count] ) );
		int half = pulses.Length / 2;
		Divide( reader, pulses[..half], first, level - 1 );
		Divide( reader, pulses[half..], count - first, level - 1 );
	}
}
