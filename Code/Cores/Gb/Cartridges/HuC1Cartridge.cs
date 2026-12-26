namespace Emulotl.Gb;

public sealed class HuC1Cartridge( Gb gb, byte[] rom, CartridgeHeader header ) : Cartridge( gb, rom, header )
{
	private const int InfraredMode = 0xE;

	private bool _isInfraredMapped;
	private bool _isLit;

	public override bool HasInfrared => true;
	public override bool IsSensingInfrared => _isInfraredMapped;
	public override bool IsInfraredLit => _isLit;

	public override void Reset()
	{
		base.Reset();
		_isInfraredMapped = _isLit = false;
	}

	public override void WriteRom( ushort address, byte value )
	{
		switch ( address >> 13 )
		{
			case 0:
				_isInfraredMapped = (value & 0xF) == InfraredMode;
				break;
			case 1:
				RomBank = value & 0x3F;
				break;
			case 2:
				RamBank = value & 7;
				break;
		}
	}

	public override byte ReadRam( ushort address )
	{
		return _isInfraredMapped ? (byte)(0xC0 | (Gb.Infrared.IsReceiving ? 1 : 0)) : ReadRamBank( address, RamBank );
	}

	public override void WriteRam( ushort address, byte value )
	{
		if ( _isInfraredMapped )
			_isLit = (value & 1) != 0;
		else
			WriteRamBank( address, RamBank, value );
	}

	public override void DoSavestate( Savestate file )
	{
		base.DoSavestate( file );
		file.Var( ref _isInfraredMapped );
		file.Var( ref _isLit );
	}
}
