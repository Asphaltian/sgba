namespace Emulotl.Gb;

public sealed class CameraSensor( Gb gb )
{
	private const int Width = 128;
	private const int Height = 112;
	private const int Shoot = 0;
	private const int Gain = 1;
	private const int ExposureHigh = 2;
	private const int ExposureLow = 3;
	private const int Edge = 4;
	private const int Pattern = 6;
	private const int RegisterCount = 0x36;
	private const byte Busy = 1;
	private const int EnhancedEdges = 0xE0;
	private const int SetupLength = 129792;
	private const int ExtraSetupLength = 2048;

	private static readonly double[] Gains =
	[
		0.8809390, 0.9149149, 0.9457498, 0.9739758, 1.0000000, 1.0241412, 1.0466537, 1.0677433,
		1.0875793, 1.1240310, 1.1568911, 1.1868043, 1.2142561, 1.2396208, 1.2743837, 1.3157323,
		1.3525190, 1.3856512, 1.4157897, 1.4434309, 1.4689574, 1.4926697, 1.5148087, 1.5355703,
		1.5551159, 1.5735801, 1.5910762, 1.6077008, 1.6235366, 1.6386550, 1.6531183, 1.6669808
	];

	private static readonly double[] EdgeRatios = [0.5, 0.75, 1, 1.25, 2, 3, 4, 5];

	private readonly byte[] _registers = new byte[RegisterCount];
	private int _countdown;
	private byte _alignment;
	private uint _noise;

	public bool IsBusy => (_registers[Shoot] & Busy) != 0;

	public void Reset()
	{
		Array.Clear( _registers );
		_countdown = _alignment = 0;
		_noise = 0;
	}

	public void Run( int cycles )
	{
		_alignment += (byte)cycles;
		if ( _countdown == 0 )
			return;

		_countdown = Math.Max( _countdown - cycles, 0 );
		if ( _countdown == 0 )
			_registers[Shoot] &= unchecked((byte)~Busy);
	}

	public byte ReadRegister( int register ) => register == Shoot ? _registers[Shoot] : (byte)0;

	public void WriteRegister( int register, byte value )
	{
		if ( register >= RegisterCount )
			return;

		if ( register == Shoot )
			value = StartPicture( (byte)(value & 7) );
		_registers[register] = value;
	}

	public byte ReadPicture( int offset )
	{
		int left = (offset >> 4 & 0xF) * 8;
		int y = (offset >> 8) * 8 + (offset >> 1 & 7);
		int plane = offset & 1;
		int row = 0;
		for ( int x = left; x < left + 8; x++ )
			row = row << 1 | Shade( x, y ) >> plane & 1;
		return (byte)row;
	}

	public void DoSavestate( Savestate file )
	{
		file.VarArray( _registers );
		file.Var( ref _countdown );
		file.Var( ref _alignment );
		file.Var( ref _noise );
	}

	private byte StartPicture( byte value )
	{
		_noise = gb.NextRandom();
		if ( IsBusy )
			return (byte)(value | Busy);

		if ( (value & Busy) != 0 )
		{
			int exposure = _registers[ExposureHigh] << 8 | _registers[ExposureLow];
			int extra = (_registers[Gain] & 0x80) != 0 ? 0 : ExtraSetupLength;
			_countdown = SetupLength + extra + exposure * 64 + (_alignment & 4);
		}

		return value;
	}

	private int Shade( int x, int y )
	{
		long color = ReadLight( x, y );
		if ( (_registers[Gain] & EnhancedEdges) == EnhancedEdges )
		{
			double ratio = EdgeRatios[_registers[Edge] >> 4 & 7];
			color = (long)(color + color * 4 * ratio);
			color = (long)(color - ReadLight( x - 1, y ) * ratio);
			color = (long)(color - ReadLight( x + 1, y ) * ratio);
			color = (long)(color - ReadLight( x, y - 1 ) * ratio);
			color = (long)(color - ReadLight( x, y + 1 ) * ratio);
		}

		int pattern = Pattern + ((x & 3) + (y & 3) * 4) * 3;
		for ( int shade = 3; shade > 0; shade-- )
		{
			if ( color < _registers[pattern++] )
				return shade;
		}

		return 0;
	}

	private long ReadLight( int x, int y )
	{
		x = x == Width ? Width - 1 : x is < 0 or > Width ? 0 : x;
		y = y == Height ? Height - 1 : y is < 0 or > Height ? 0 : y;
		long color = (long)(Noise( x, y ) * Gains[_registers[Gain] & 0x1F]);
		return color * ((_registers[ExposureHigh] << 8) + _registers[ExposureLow]) / 0x1000;
	}

	private int Noise( int x, int y )
	{
		int hash = 0;
		for ( uint value = (uint)(x * 151 + y * 149) ^ _noise; value != 0; value <<= 1 )
		{
			hash <<= 1;
			if ( (hash & 0x100) != 0 )
				hash ^= 0x101;
			if ( (value & 0x80000000) != 0 )
				hash ^= 0xA1;
		}

		return hash & 0xFF;
	}
}
