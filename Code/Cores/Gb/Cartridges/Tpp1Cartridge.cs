namespace Emulotl.Gb;

public sealed class Tpp1Cartridge : Cartridge
{
	private const byte Type = 0xBC;
	private const int TypeOffset = 0x147;
	private const int RamSizeOffset = 0x152;
	private const int FeaturesOffset = 0x153;
	private const int RumbleFeature = 1;
	private const int BatteryFeature = 8;

	private enum Mode
	{
		Registers = 0,
		ReadRam = 2,
		WriteRam = 3,
		Clock = 5
	}

	private readonly WeekClock _clock = new();
	private Mode _mode;

	public Tpp1Cartridge( Gb gb, byte[] rom ) : base( gb, rom, new CartridgeHeader( Type, true, true, true, true, ReadRamSize( rom ) ) ) { }

	protected override bool HasRumble => (Rom[FeaturesOffset] & RumbleFeature) != 0;
	protected override bool HasBattery => (Rom[FeaturesOffset] & BatteryFeature) != 0;
	protected override RealTimeClock Clock => _clock;

	public static bool Matches( byte[] rom ) => rom[TypeOffset] == Type && rom[TypeOffset + 2] == 0xC1 && rom[TypeOffset + 3] == 0x65;

	public override void Reset()
	{
		base.Reset();
		_mode = Mode.Registers;
	}

	public override void WriteRom( ushort address, byte value )
	{
		switch ( address & 3 )
		{
			case 0:
				RomBank = RomBank & 0xFF00 | value;
				break;
			case 1:
				RomBank = RomBank & 0xFF | value << 8;
				break;
			case 2:
				RamBank = value;
				break;
			default:
				RunCommand( value );
				break;
		}
	}

	public override byte ReadRam( ushort address ) => _mode switch
	{
		Mode.Registers => ReadRegister( address & 3 ),
		Mode.Clock => _clock.ReadLatched( address & 3 ^ 3 ),
		_ => ReadRamBank( address, RamBank )
	};

	public override void WriteRam( ushort address, byte value )
	{
		if ( _mode == Mode.WriteRam )
			WriteRamBank( address, RamBank, value );
		else if ( _mode == Mode.Clock )
			_clock.WriteLatched( address & 3 ^ 3, value );
	}

	public override void DoSavestate( Savestate file )
	{
		base.DoSavestate( file );
		int mode = (int)_mode;
		file.Var( ref mode );
		_mode = (Mode)mode;
	}

	private static int ReadRamSize( byte[] rom ) => rom[RamSizeOffset] is >= 1 and <= 9 ? RamBankSize << rom[RamSizeOffset] - 1 : 0;

	private byte ReadRegister( int register ) => register switch
	{
		0 => (byte)RomBank,
		1 => (byte)(RomBank >> 8),
		2 => (byte)RamBank,
		_ => (byte)(RumbleStrength | _clock.State)
	};

	private void RunCommand( byte command )
	{
		switch ( command )
		{
			case 0 or 2 or 3 or 5:
				_mode = (Mode)command;
				break;
			case 0x10:
				_clock.Latch();
				MarkDirty();
				break;
			case 0x11:
				_clock.SetFromLatched();
				MarkDirty();
				break;
			case 0x14:
				_clock.ClearOverflow();
				break;
			case 0x18:
				_clock.Stop();
				break;
			case 0x19:
				_clock.Start();
				break;
			case >= 0x20 and <= 0x23:
				RumbleStrength = command & 3;
				break;
		}
	}
}
