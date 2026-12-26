namespace Emulotl.Gb;

public sealed class CameraCartridge( Gb gb, byte[] rom, CartridgeHeader header ) : Cartridge( gb, rom, header )
{
	private const int PictureStart = 0xA100;
	private const int PictureEnd = 0xAF00;

	private readonly CameraSensor _sensor = new( gb );
	private bool _isSensorMapped;

	public override void Reset()
	{
		base.Reset();
		_isSensorMapped = false;
		_sensor.Reset();
	}

	public override void RunClocked( int cycles )
	{
		if ( !Gb.Cpu.IsSuspended )
			_sensor.Run( cycles );
	}

	public override void WriteRom( ushort address, byte value )
	{
		switch ( address >> 13 )
		{
			case 0:
				IsRamEnabled = IsRamKey( value );
				break;
			case 1:
				RomBank = value;
				break;
			case 2:
				RamBank = value & 0xF;
				_isSensorMapped = (value & 0x10) != 0;
				break;
		}
	}

	public override byte ReadRam( ushort address )
	{
		if ( _isSensorMapped )
			return _sensor.ReadRegister( address & 0x7F );
		if ( _sensor.IsBusy )
			return 0;
		if ( RamBank == 0 && address is >= PictureStart and < PictureEnd )
			return _sensor.ReadPicture( address - PictureStart );
		return ReadRamBank( address, RamBank );
	}

	public override void WriteRam( ushort address, byte value )
	{
		if ( _isSensorMapped )
			_sensor.WriteRegister( address & 0x7F, value );
		else if ( !_sensor.IsBusy )
			base.WriteRam( address, value );
	}

	public override void DoSavestate( Savestate file )
	{
		base.DoSavestate( file );
		file.Var( ref _isSensorMapped );
		_sensor.DoSavestate( file );
	}
}
