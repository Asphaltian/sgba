namespace Emulotl.Gb;

public abstract class Cartridge : ISaveData
{
	protected const int BankSize = 0x4000;
	protected const int RamBankSize = 0x2000;

	private const byte RamKey = 0x0A;

	protected readonly Gb Gb;
	protected readonly CartridgeHeader Header;
	protected readonly byte[] Rom;
	protected readonly byte[] Ram;

	protected int FixedBank;
	protected int RomBank;
	protected int RamBank;
	protected bool IsRamEnabled;
	protected int RumbleStrength;

	private readonly SaveSettler _settler = new();
	private int _rumbleOn;
	private int _rumbleOff;

	protected Cartridge( Gb gb, byte[] rom, CartridgeHeader header )
	{
		Gb = gb;
		Rom = rom;
		Header = header;
		Ram = new byte[header.RamSize];
		Array.Fill( Ram, (byte)0xFF );
	}

	public float Rumble { get; private set; }
	public virtual bool HasInfrared => false;
	public virtual bool IsSensingInfrared => false;
	public virtual bool IsInfraredLit => false;

	protected virtual bool HasRumble => Header.HasRumble;
	protected virtual bool HasBattery => Header.HasBattery;
	protected virtual RealTimeClock Clock => null;

	byte[] ISaveData.Data => !HasBattery ? [] : Clock is { } clock ? [.. Ram, .. clock.Save()] : Ram;

	public static Cartridge Create( Gb gb, byte[] romData )
	{
		if ( !CartridgeHeader.IsValid( romData ) )
			throw new RomException( "#error.corrupt", "The file is too short for a Game Boy game" );

		byte[] rom = CartridgeHeader.Pad( romData );
		if ( Tpp1Cartridge.Matches( rom ) )
			return new Tpp1Cartridge( gb, rom );

		CartridgeHeader header = CartridgeHeader.Read( rom );
		return header.Type switch
		{
			0x01 or 0x02 or 0x03 => new Mbc1Cartridge( gb, rom, header ),
			0x05 or 0x06 => new Mbc2Cartridge( gb, rom, header ),
			0x0B or 0x0C or 0x0D => new Mmm01Cartridge( gb, rom, header ),
			>= 0x0F and <= 0x13 => new Mbc3Cartridge( gb, rom, header ),
			>= 0x19 and <= 0x1E => new Mbc5Cartridge( gb, rom, header ),
			0x22 => new Mbc7Cartridge( gb, rom, header ),
			0xFC => new CameraCartridge( gb, rom, header ),
			0xFE => new HuC3Cartridge( gb, rom, header ),
			0xFF => new HuC1Cartridge( gb, rom, header ),
			_ => new PlainCartridge( gb, rom, header )
		};
	}

	public virtual void Reset()
	{
		FixedBank = 0;
		RomBank = 1;
		RamBank = 0;
		IsRamEnabled = false;
		RumbleStrength = _rumbleOn = _rumbleOff = 0;
		Rumble = 0;
	}

	public byte ReadFixedRom( ushort address ) => Rom[(address & BankSize - 1) + FixedBank * BankSize & Rom.Length - 1];

	public byte ReadRom( ushort address ) => Rom[(address & BankSize - 1) + RomBank * BankSize & Rom.Length - 1];

	public abstract void WriteRom( ushort address, byte value );

	public virtual byte ReadRam( ushort address ) => IsRamEnabled ? ReadRamBank( address, RamBank ) : Gb.Memory.ReadOpenBus();

	public virtual void WriteRam( ushort address, byte value )
	{
		if ( IsRamEnabled )
			WriteRamBank( address, RamBank, value );
	}

	public virtual void SetMotion( MotionState motion ) { }

	public virtual void RunClocked( int cycles ) { }

	public void Run( int cycles )
	{
		Clock?.Run( cycles );
		_rumbleOn += RumbleStrength & 3;
		_rumbleOff += 3 - (RumbleStrength & 3);
	}

	public void FinishPicture()
	{
		int total = _rumbleOn + _rumbleOff;
		if ( HasRumble && total != 0 )
			Rumble = _rumbleOn / (float)total;
		_rumbleOn = _rumbleOff = 0;
	}

	public int BankOf( ushort address ) => address switch
	{
		< 0x4000 => FixedBank,
		< 0x8000 => RomBank,
		_ => Ram.Length == 0 ? RamBank : (RamBank * RamBankSize & Ram.Length - 1) / RamBankSize
	};

	public void Load( byte[] data )
	{
		data.AsSpan( 0, Math.Min( data.Length, Ram.Length ) ).CopyTo( Ram );
		Clock?.Load( data.AsSpan( Math.Min( data.Length, Ram.Length ) ) );
	}

	public bool ConsumeDirty() => _settler.Consume();

	public virtual void DoSavestate( Savestate file )
	{
		file.Section( "CART" );
		file.VarArray( Ram );
		file.Var( ref FixedBank );
		file.Var( ref RomBank );
		file.Var( ref RamBank );
		file.Var( ref IsRamEnabled );
		file.Var( ref RumbleStrength );
		Clock?.DoSavestate( file );
	}

	protected static bool IsRamKey( byte value ) => (value & 0xF) == RamKey;

	protected void MarkDirty() => _settler.Mark();

	protected byte ReadRamBank( ushort address, int bank )
	{
		return Ram.Length == 0 ? Gb.Memory.ReadOpenBus() : Ram[(address & RamBankSize - 1) + bank * RamBankSize & Ram.Length - 1];
	}

	protected void WriteRamBank( ushort address, int bank, byte value )
	{
		if ( Ram.Length == 0 )
			return;

		Ram[(address & RamBankSize - 1) + bank * RamBankSize & Ram.Length - 1] = value;
		MarkDirty();
	}
}
