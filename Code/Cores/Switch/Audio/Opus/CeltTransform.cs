using Complex = System.Numerics.Vector2;

namespace Emulotl.Switch;

public sealed class CeltTransform
{
	public const int Overlap = 120;

	private static readonly int[] _factors = [4, 4, 2, 3, 5];
	private static readonly CeltTransform[] _transforms = [new( 480 ), new( 240 ), new( 120 ), new( 60 )];

	public static readonly float[] Window = MakeWindow();

	private readonly int _size;
	private readonly Complex[] _roots;
	private readonly Complex[] _twist;

	private CeltTransform( int size )
	{
		_size = size;
		_roots = new Complex[size];
		_twist = new Complex[size];
		for ( int i = 0; i < size; i++ )
		{
			_roots[i] = Root( -(double)i / size );
			_twist[i] = Root( -(i + 0.125) / (4 * size) );
		}
	}

	private static Complex Root( double turn )
	{
		(double sine, double cosine) = Math.SinCos( 2 * Math.PI * turn );
		return new Complex( (float)cosine, (float)sine );
	}

	private static float[] MakeWindow()
	{
		float[] window = new float[Overlap];
		for ( int i = 0; i < Overlap; i++ )
		{
			double sine = Math.Sin( 0.5 * Math.PI * (i + 0.5) / Overlap );
			window[i] = (float)Math.Sin( 0.5 * Math.PI * sine * sine );
		}

		return window;
	}

	public static void Invert( ReadOnlySpan<float> source, int stride, Span<float> target, int shift )
		=> _transforms[shift].Invert( source, stride, target );

	private void Invert( ReadOnlySpan<float> source, int stride, Span<float> target )
	{
		Span<Complex> input = stackalloc Complex[_size];
		Span<Complex> output = stackalloc Complex[_size];
		int last = 2 * _size - 1;
		for ( int i = 0; i < _size; i++ )
			input[i] = Multiply( new Complex( source[2 * i * stride], source[(last - 2 * i) * stride] ), _twist[i] );

		Transform( input, 1, output, 0 );

		Span<float> body = target.Slice( Overlap / 2, 2 * _size );
		for ( int i = 0; i < _size; i++ )
		{
			Complex value = Multiply( output[i], _twist[i] );
			body[2 * i] = value.Y;
			body[last - 2 * i] = -value.X;
		}

		for ( int i = 0; i < Overlap / 2; i++ )
		{
			int mirror = Overlap - 1 - i;
			(float before, float after) = (target[i], target[mirror]);
			target[i] = Window[mirror] * before - Window[i] * after;
			target[mirror] = Window[i] * before + Window[mirror] * after;
		}
	}

	private void Transform( ReadOnlySpan<Complex> input, int stride, Span<Complex> output, int level )
	{
		if ( output.Length == 1 )
		{
			output[0] = input[0];
			return;
		}

		while ( output.Length % _factors[level] != 0 )
			level++;

		int factor = _factors[level];
		int size = output.Length / factor;
		for ( int i = 0; i < factor; i++ )
			Transform( input[(i * stride)..], stride * factor, output.Slice( i * size, size ), level + 1 );

		Span<Complex> parts = stackalloc Complex[factor];
		for ( int i = 0; i < size; i++ )
		{
			for ( int part = 0; part < factor; part++ )
				parts[part] = Multiply( output[i + part * size], _roots[i * part * stride] );
			Combine( parts, output[i..], size );
		}
	}

	private void Combine( ReadOnlySpan<Complex> parts, Span<Complex> output, int step )
	{
		int turn = _size / parts.Length;
		for ( int i = 0; i < parts.Length; i++ )
		{
			Complex sum = parts[0];
			for ( int part = 1; part < parts.Length; part++ )
				sum += Multiply( parts[part], _roots[i * part % parts.Length * turn] );
			output[i * step] = sum;
		}
	}

	private static Complex Multiply( Complex left, Complex right )
		=> new( left.X * right.X - left.Y * right.Y, left.X * right.Y + left.Y * right.X );
}
