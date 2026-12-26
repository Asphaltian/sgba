namespace Emulotl.Switch;

public sealed class SilkCodebook
{
	private const int ResidualValues = 9;
	private const int LargestResidual = 4;
	private const int VectorCount = 32;

	private static readonly byte[] _extensionModel = [100, 40, 16, 7, 3, 1, 0];

	public static readonly SilkCodebook Narrow = new()
	{
		Order = 10,
		_step = 11796,
		_vectors = SilkSpectrumTables.NarrowVectors,
		_weights = SilkSpectrumTables.NarrowWeights,
		_vectorModel = SilkSpectrumTables.NarrowVectorModel,
		_selectors = SilkSpectrumTables.NarrowSelectors,
		_residualModel = SilkSpectrumTables.NarrowResidualModel,
		_predictors = SilkSpectrumTables.NarrowPredictors,
		_spacing = SilkSpectrumTables.NarrowSpacing,
	};

	public static readonly SilkCodebook Wide = new()
	{
		Order = 16,
		_step = 9830,
		_vectors = SilkSpectrumTables.WideVectors,
		_weights = SilkSpectrumTables.WideWeights,
		_vectorModel = SilkSpectrumTables.WideVectorModel,
		_selectors = SilkSpectrumTables.WideSelectors,
		_residualModel = SilkSpectrumTables.WideResidualModel,
		_predictors = SilkSpectrumTables.WidePredictors,
		_spacing = SilkSpectrumTables.WideSpacing,
	};

	private int _step;
	private byte[] _vectors;
	private short[] _weights;
	private byte[] _vectorModel;
	private byte[] _selectors;
	private byte[] _residualModel;
	private byte[] _predictors;
	private short[] _spacing;

	public int Order { get; private init; }

	public void Read( OpusReader reader, bool isVoiced, Span<short> lines )
	{
		int vector = reader.ReadSymbol( _vectorModel.AsSpan( isVoiced ? VectorCount : 0, VectorCount ) );
		Span<int> residuals = stackalloc int[Order];
		for ( int i = 0; i < Order; i++ )
			residuals[i] = ReadResidual( reader, _residualModel.AsSpan( (Select( vector, i ) >> 1) * ResidualValues, ResidualValues ) );

		int value = 0;
		for ( int i = Order - 1; i >= 0; i-- )
		{
			int predictor = _predictors[i + (Select( vector, i ) & 1) * (Order - 1)];
			int residual = (residuals[i] << 10) - Math.Sign( residuals[i] ) * 102;
			value = ((short)value * predictor >> 8) + SilkMath.MultiplyHalf( residual, _step );
			int index = vector * Order + i;
			lines[i] = (short)Math.Clamp( ((short)value << 14) / _weights[index] + (_vectors[index] << 7), 0, short.MaxValue );
		}

		SilkFilter.KeepSpaced( lines[..Order], _spacing );
	}

	private int Select( int vector, int index ) => _selectors[(vector * Order + index) / 2] >> (index & 1) * 4 & 0xF;

	private static int ReadResidual( OpusReader reader, ReadOnlySpan<byte> model )
	{
		int value = reader.ReadSymbol( model ) - LargestResidual;
		if ( value == -LargestResidual )
			value -= reader.ReadSymbol( _extensionModel );
		else if ( value == LargestResidual )
			value += reader.ReadSymbol( _extensionModel );
		return value;
	}
}
