namespace Emulotl.Gb;

public readonly record struct CartridgeHeader( byte Type, bool HasRam, bool HasBattery, bool HasClock, bool HasRumble, int RamSize )
{
	private const int LogoStart = 0x104;
	private const int LogoSize = 0x30;
	private const int TypeOffset = 0x147;
	private const int RamSizeOffset = 0x149;
	private const int Size = 0x150;
	private const int SmallRom = 0x8000;
	private const int MulticartBank = 0x40000;
	private const byte UnbankedType = 0x00;
	private const byte Mmm01Type = 0x0B;
	private const byte Mbc3Type = 0x11;

	public static CartridgeHeader Read( byte[] rom )
	{
		byte type = rom[TypeOffset];
		int start = 0;
		int menu = rom.Length - SmallRom;
		if ( IsMmm01( type ) )
		{
			MoveMenuToEnd( rom );
			start = menu;
		}
		else if ( menu > 0 && HasSameLogo( rom, menu ) && FindMenuType( rom[menu + TypeOffset] ) is { } menuType )
		{
			type = menuType;
			start = menu;
		}
		else if ( type == UnbankedType && menu > 0 )
		{
			type = Mbc3Type;
		}

		int sizeCode = rom[start + RamSizeOffset];
		CartridgeHeader header = OfType( type );
		if ( !header.HasRam && IsBanked( type ) && rom[RamSizeOffset] != 0 )
			header = OfType( (byte)(type + 1) );
		return header with { RamSize = header.HasRam ? ReadRamSize( type, sizeCode ) : 0 };
	}

	public static byte[] Pad( byte[] rom )
	{
		int size = (int)System.Numerics.BitOperations.RoundUpToPowerOf2( (uint)Math.Max( rom.Length, SmallRom ) );
		byte[] padded = new byte[size];
		Array.Fill( padded, (byte)0xFF );
		rom.CopyTo( padded, 0 );
		return padded;
	}

	public static bool IsValid( byte[] rom ) => rom?.Length >= Size;

	public static bool IsMulticart( byte[] rom ) => rom.Length >= MulticartBank + 0x4000 && HasSameLogo( rom, MulticartBank );

	private static bool IsBanked( byte type ) => type is 0x01 or 0x05 or 0x0B or 0x0F or 0x11 or 0x19 or 0x1C;

	private static bool IsMmm01( byte type ) => type is >= Mmm01Type and <= 0x0D;

	private static byte? FindMenuType( byte type ) => IsMmm01( type ) ? type : type == Mbc3Type ? Mmm01Type : null;

	private static bool HasSameLogo( byte[] rom, int bank )
	{
		return rom.AsSpan( LogoStart, LogoSize ).SequenceEqual( rom.AsSpan( bank + LogoStart, LogoSize ) );
	}

	private static void MoveMenuToEnd( byte[] rom )
	{
		byte[] menu = rom[..SmallRom];
		Array.Copy( rom, SmallRom, rom, 0, rom.Length - SmallRom );
		menu.CopyTo( rom, rom.Length - SmallRom );
	}

	private static CartridgeHeader OfType( byte type )
	{
		bool hasRam = type is 0x02 or 0x03 or 0x05 or 0x06 or 0x0C or 0x0D or 0x10 or 0x12 or 0x13 or 0x1A or 0x1B or 0x1D or 0x1E or 0x22 or >= 0xFC and not 0xFD;
		bool hasBattery = type is 0x03 or 0x06 or 0x0D or 0x0F or 0x10 or 0x13 or 0x1B or 0x1E or 0x22 or >= 0xFC and not 0xFD;
		return new CartridgeHeader( type, hasRam, hasBattery, type is 0x0F or 0x10 or 0xFE, type is >= 0x1C and <= 0x1E, 0 );
	}

	private static int ReadRamSize( byte type, int code ) => type switch
	{
		0x05 or 0x06 => 0x200,
		0x22 => 0x100,
		_ => code switch
		{
			1 => 0x800,
			2 => 0x2000,
			3 => 0x8000,
			4 => 0x20000,
			5 => 0x10000,
			_ => 0
		}
	};
}
