namespace Emulotl.Gb;

public sealed class BandLimitedChannel
{
	public const int Width = 64;

	private const int Phases = 256;
	private const int PhaseShift = 20;
	private const int OneShift = 16;
	private const int One = 1 << OneShift;
	private const int BufferLength = Width * 2;
	private const int AudibleStep = 4;
	private const int SilenceLength = 4000;
	private const double LowPass = 15.0 / 16.0;

	[SkipHotload] private static int[] _steps;

	private readonly int[] _table = _steps ??= BuildSteps();
	private readonly int[] _left = new int[BufferLength];
	private readonly int[] _right = new int[BufferLength];
	private int _position;
	private int _inputLeft;
	private int _inputRight;
	private int _sumLeft;
	private int _sumRight;
	private short _heardLeft;
	private short _heardRight;
	private int _silence;

	public void Reset()
	{
		Array.Clear( _left );
		Array.Clear( _right );
		_position = _inputLeft = _inputRight = _sumLeft = _sumRight = _silence = 0;
		_heardLeft = _heardRight = 0;
	}

	public void Update( int left, int right, uint fraction )
	{
		if ( left == _inputLeft && right == _inputRight )
			return;

		int deltaLeft = left - _inputLeft;
		int deltaRight = right - _inputRight;
		_inputLeft = left;
		_inputRight = right;

		int phase = (int)(fraction >> PhaseShift);
		int start = _position + phase / Phases;
		ReadOnlySpan<int> steps = _table.AsSpan( (phase & Phases - 1) * Width, Width );
		for ( int i = 0; i < steps.Length; i++ )
		{
			int offset = start + i & BufferLength - 1;
			_left[offset] += deltaLeft * steps[i];
			_right[offset] += deltaRight * steps[i];
		}
	}

	public (short Left, short Right) Read( int multiplier )
	{
		_sumLeft += _left[_position];
		_sumRight += _right[_position];
		_left[_position] = _right[_position] = 0;
		_position = _position + 1 & BufferLength - 1;

		short left = (short)(_sumLeft * multiplier >> OneShift);
		short right = (short)(_sumRight * multiplier >> OneShift);
		if ( Math.Abs( left - _heardLeft ) > AudibleStep || Math.Abs( right - _heardRight ) > AudibleStep )
		{
			_silence = 0;
			_heardLeft = left;
			_heardRight = right;
			return (left, right);
		}

		if ( _silence == SilenceLength )
			return (_heardLeft, _heardRight);

		_silence++;
		return (left, right);
	}

	private static int[] BuildSteps()
	{
		double[] master = BuildImpulse();
		int[] steps = new int[Phases * Width];
		for ( int phase = 0; phase < Phases; phase++ )
		{
			int error = One;
			for ( int i = 0; i < Width; i++ )
			{
				double sum = 0;
				for ( int index = Math.Max( i * Phases - phase, 0 ); index < (i + 1) * Phases - phase; index++ )
					sum += master[index];

				int step = (int)(sum * One);
				error -= step;
				steps[phase * Width + i] = step;
			}

			steps[phase * Width + Width / 2] += error;
		}

		return steps;
	}

	private static double[] BuildImpulse()
	{
		double[] impulse = new double[Width * Phases];
		double sum = 0;
		for ( int i = 0; i < impulse.Length; i++ )
		{
			double angle = 2 * Math.PI * i / impulse.Length;
			double window = 7938 / 18608.0 - 9240 / 18608.0 * Math.Cos( angle ) + 1430 / 18608.0 * Math.Cos( 2 * angle );
			double x = (i - impulse.Length / 2) * (Math.PI / Phases * LowPass);
			impulse[i] = (x == 0 ? 1 : Math.Sin( x ) / x) * window;
			sum += impulse[i];
		}

		for ( int i = 0; i < impulse.Length; i++ )
			impulse[i] /= sum;
		return impulse;
	}
}
