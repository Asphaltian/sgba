namespace Emulotl.Switch;

public struct Biquad
{
	private float _first;
	private float _second;

	public void Process( Span<float> samples, in BiquadSettings settings )
	{
		for ( int i = 0; i < samples.Length; i++ )
		{
			float input = samples[i];
			float output = input * settings.B0 + _first;
			_first = input * settings.B1 + output * settings.A1 + _second;
			_second = input * settings.B2 + output * settings.A2;
			samples[i] = output;
		}
	}
}

public readonly struct BiquadSettings
{
	private const int IntegerSize = 12;
	private const int FloatSize = 24;
	private const float Unit = 1f / (1 << 14);

	public readonly bool IsEnabled;
	public readonly float B0;
	public readonly float B1;
	public readonly float B2;
	public readonly float A1;
	public readonly float A2;

	public BiquadSettings( bool isEnabled, ReadOnlySpan<byte> coefficients, bool isFloat )
	{
		IsEnabled = isEnabled;
		B0 = Read( coefficients, 0, isFloat );
		B1 = Read( coefficients, 1, isFloat );
		B2 = Read( coefficients, 2, isFloat );
		A1 = Read( coefficients, 3, isFloat );
		A2 = Read( coefficients, 4, isFloat );
	}

	public static int GetSize( bool isFloat ) => isFloat ? FloatSize : IntegerSize;

	public static BiquadSettings Read( ReadOnlySpan<byte> data, bool isFloat )
		=> new( data[0] != 0, data[(isFloat ? sizeof( float ) : sizeof( short ))..], isFloat );

	private static float Read( ReadOnlySpan<byte> data, int index, bool isFloat ) => isFloat
		? RendererData.ReadSingle( data, index * sizeof( float ) )
		: RendererData.ReadInt16( data, index * sizeof( short ) ) * Unit;
}
