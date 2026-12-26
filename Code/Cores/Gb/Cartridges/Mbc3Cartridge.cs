namespace Emulotl.Gb;

public sealed class Mbc3Cartridge : Cartridge
{
	private const int LargeRom = 0x200000;
	private const int LargeRam = 0x8000;

	private readonly DayClock _clock;
	private readonly bool _isMbc30;
	private bool _isClockMapped;

	public Mbc3Cartridge( Gb gb, byte[] rom, CartridgeHeader header ) : base( gb, rom, header )
	{
		_isMbc30 = rom.Length > LargeRom || Ram.Length > LargeRam;
		if ( header.HasClock )
			_clock = new DayClock();
	}

	protected override RealTimeClock Clock => _clock;

	public override void Reset()
	{
		base.Reset();
		_isClockMapped = false;
	}

	public override void WriteRom( ushort address, byte value )
	{
		switch ( address >> 13 )
		{
			case 0:
				IsRamEnabled = IsRamKey( value );
				break;
			case 1:
				RomBank = Math.Max( _isMbc30 ? value : value & 0x7F, 1 );
				break;
			case 2:
				RamBank = value & 7;
				_isClockMapped = (value & 8) != 0;
				break;
			default:
				_clock?.Latch();
				MarkDirty();
				break;
		}
	}

	public override byte ReadRam( ushort address )
	{
		if ( !IsRamEnabled )
			return base.ReadRam( address );
		if ( _isClockMapped && _clock is not null )
			return RamBank < DayClock.RegisterCount ? _clock.ReadLatched( RamBank ) : Gb.Memory.ReadOpenBus();
		return Ram.Length != 0 && IsBankMissing ? (byte)0xFF : ReadRamBank( address, EffectiveBank );
	}

	public override void WriteRam( ushort address, byte value )
	{
		if ( !IsRamEnabled )
			return;

		if ( _isClockMapped && _clock is not null )
			_clock.Write( RamBank, value );
		else if ( !IsBankMissing )
			WriteRamBank( address, EffectiveBank, value );
	}

	public override void DoSavestate( Savestate file )
	{
		base.DoSavestate( file );
		file.Var( ref _isClockMapped );
	}

	private bool IsBankMissing => !_isMbc30 && _clock is not null && RamBank > 3;

	private int EffectiveBank => _isMbc30 ? RamBank : RamBank & 3;
}
