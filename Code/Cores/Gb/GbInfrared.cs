namespace Emulotl.Gb;

public sealed class GbInfrared( Gb gb )
{
	private const int NoiseLength = 2048;
	private const int WarmUpLength = 32000;
	private const int DecayLength = 23000;
	private const int MaxWarmUp = WarmUpLength + NoiseLength;
	private const int MaxDecay = DecayLength + NoiseLength + DecayLength;

	private int _warmUp;
	private int _decay;
	private bool _isReceiving;

	public GbInfrared Partner { get; set; }
	public bool IsReceiving => _isReceiving;

	private bool IsLit => gb.Cartridge.IsInfraredLit || (gb.Io[Register.RP] & 1) != 0;

	public void Reset()
	{
		_warmUp = _decay = 0;
		_isReceiving = false;
	}

	public byte Read()
	{
		int value = gb.Io[Register.RP] & 0xC1 | 0x2E;
		if ( (value & 0xC0) == 0xC0 && _isReceiving )
			value &= ~2;
		return (byte)value;
	}

	public void Run( int cycles )
	{
		if ( !gb.IsColorMode && !gb.Cartridge.HasInfrared )
			return;

		bool isSensing = (gb.Io[Register.RP] & 0xC0) == 0xC0 || gb.Cartridge.IsSensingInfrared;
		bool isLit = isSensing && (IsLit || Partner?.IsLit == true);
		_warmUp = Math.Clamp( _warmUp + (isSensing ? cycles : -cycles), 0, MaxWarmUp );
		if ( _warmUp < WarmUpLength )
			isLit = false;
		else if ( _warmUp != MaxWarmUp )
			isLit &= Noise() < _warmUp - WarmUpLength;

		_decay = Math.Clamp( _decay + (isLit ? cycles : -cycles), 0, MaxDecay );
		if ( _decay >= DecayLength + NoiseLength )
			isLit = false;
		else if ( _decay >= DecayLength )
			isLit &= Noise() > _decay - DecayLength;
		_isReceiving = isLit;
	}

	public void DoSavestate( Savestate file )
	{
		file.Section( "INFR" );
		file.Var( ref _warmUp );
		file.Var( ref _decay );
		file.Var( ref _isReceiving );
	}

	private int Noise() => ((ushort)((9 + gb.Timer.Divider) * 127 ^ gb.Video.PendingCycles * 137) >> 3) % NoiseLength;
}
