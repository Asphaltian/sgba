using Sandbox.Utility;

namespace Emulotl.Gba;

public readonly record struct GbaCartridgeOverride( string Id, SavedataType SaveType, GbaCartridgeDevices Devices = GbaCartridgeDevices.None );

public static class GbaOverrides
{
	[SkipHotload]
	private static readonly GbaCartridgeOverride[] Overrides =
	[
		new( "AWRE", SavedataType.Flash512 ),
		new( "AWRP", SavedataType.Flash512 ),
		new( "AW2E", SavedataType.Flash512 ),
		new( "AW2P", SavedataType.Flash512 ),
		new( "U3IJ", SavedataType.Eeprom, GbaCartridgeDevices.Rtc | GbaCartridgeDevices.LightSensor ),
		new( "U3IE", SavedataType.Eeprom, GbaCartridgeDevices.Rtc | GbaCartridgeDevices.LightSensor ),
		new( "U3IP", SavedataType.Eeprom, GbaCartridgeDevices.Rtc | GbaCartridgeDevices.LightSensor ),
		new( "U32J", SavedataType.Eeprom, GbaCartridgeDevices.Rtc | GbaCartridgeDevices.LightSensor ),
		new( "U32E", SavedataType.Eeprom, GbaCartridgeDevices.Rtc | GbaCartridgeDevices.LightSensor ),
		new( "U32P", SavedataType.Eeprom, GbaCartridgeDevices.Rtc | GbaCartridgeDevices.LightSensor ),
		new( "AC8J", SavedataType.Eeprom ),
		new( "AC8E", SavedataType.Eeprom ),
		new( "AC8P", SavedataType.Eeprom ),
		new( "BDKJ", SavedataType.Eeprom ),
		new( "ALGP", SavedataType.Eeprom ),
		new( "ALFJ", SavedataType.Eeprom ),
		new( "ALFE", SavedataType.Eeprom ),
		new( "ALFP", SavedataType.Eeprom ),
		new( "BDBE", SavedataType.Eeprom ),
		new( "BDBP", SavedataType.Eeprom ),
		new( "V49J", SavedataType.Sram, GbaCartridgeDevices.Rumble ),
		new( "V49E", SavedataType.Sram, GbaCartridgeDevices.Rumble ),
		new( "V49P", SavedataType.Sram, GbaCartridgeDevices.Rumble ),
		new( "PEAJ", SavedataType.Flash1M, GbaCartridgeDevices.EReader ),
		new( "PSAJ", SavedataType.Flash1M, GbaCartridgeDevices.EReader ),
		new( "PSAE", SavedataType.Flash1M, GbaCartridgeDevices.EReader ),
		new( "AFXE", SavedataType.Flash512 ),
		new( "BFTJ", SavedataType.Flash1M ),
		new( "2GBP", SavedataType.Sram, GbaCartridgeDevices.Rumble ),
		new( "AI2E", SavedataType.None ),
		new( "AI2P", SavedataType.None ),
		new( "BGWJ", SavedataType.Flash1M ),
		new( "AGFE", SavedataType.Flash512 ),
		new( "KHPJ", SavedataType.Eeprom, GbaCartridgeDevices.Tilt ),
		new( "BLJJ", SavedataType.Flash512, GbaCartridgeDevices.Rtc ),
		new( "BLJK", SavedataType.Flash512, GbaCartridgeDevices.Rtc ),
		new( "BLVJ", SavedataType.Flash512, GbaCartridgeDevices.Rtc ),
		new( "AREE", SavedataType.Sram ),
		new( "AZCE", SavedataType.Sram ),
		new( "BSME", SavedataType.Eeprom ),
		new( "AXVJ", SavedataType.Flash1M, GbaCartridgeDevices.Rtc ),
		new( "AXVE", SavedataType.Flash1M, GbaCartridgeDevices.Rtc ),
		new( "AXVP", SavedataType.Flash1M, GbaCartridgeDevices.Rtc ),
		new( "AXVI", SavedataType.Flash1M, GbaCartridgeDevices.Rtc ),
		new( "AXVS", SavedataType.Flash1M, GbaCartridgeDevices.Rtc ),
		new( "AXVD", SavedataType.Flash1M, GbaCartridgeDevices.Rtc ),
		new( "AXVF", SavedataType.Flash1M, GbaCartridgeDevices.Rtc ),
		new( "AXPJ", SavedataType.Flash1M, GbaCartridgeDevices.Rtc ),
		new( "AXPE", SavedataType.Flash1M, GbaCartridgeDevices.Rtc ),
		new( "AXPP", SavedataType.Flash1M, GbaCartridgeDevices.Rtc ),
		new( "AXPI", SavedataType.Flash1M, GbaCartridgeDevices.Rtc ),
		new( "AXPS", SavedataType.Flash1M, GbaCartridgeDevices.Rtc ),
		new( "AXPD", SavedataType.Flash1M, GbaCartridgeDevices.Rtc ),
		new( "AXPF", SavedataType.Flash1M, GbaCartridgeDevices.Rtc ),
		new( "BPEJ", SavedataType.Flash1M, GbaCartridgeDevices.Rtc ),
		new( "BPEE", SavedataType.Flash1M, GbaCartridgeDevices.Rtc ),
		new( "BPEP", SavedataType.Flash1M, GbaCartridgeDevices.Rtc ),
		new( "BPEI", SavedataType.Flash1M, GbaCartridgeDevices.Rtc ),
		new( "BPES", SavedataType.Flash1M, GbaCartridgeDevices.Rtc ),
		new( "BPED", SavedataType.Flash1M, GbaCartridgeDevices.Rtc ),
		new( "BPEF", SavedataType.Flash1M, GbaCartridgeDevices.Rtc ),
		new( "B24E", SavedataType.Flash1M ),
		new( "B24P", SavedataType.Flash1M ),
		new( "BPRJ", SavedataType.Flash1M ),
		new( "BPRE", SavedataType.Flash1M ),
		new( "BPRP", SavedataType.Flash1M ),
		new( "BPRI", SavedataType.Flash1M ),
		new( "BPRS", SavedataType.Flash1M ),
		new( "BPRD", SavedataType.Flash1M ),
		new( "BPRF", SavedataType.Flash1M ),
		new( "BPGJ", SavedataType.Flash1M ),
		new( "BPGE", SavedataType.Flash1M ),
		new( "BPGP", SavedataType.Flash1M ),
		new( "BPGI", SavedataType.Flash1M ),
		new( "BPGS", SavedataType.Flash1M ),
		new( "BPGD", SavedataType.Flash1M ),
		new( "BPGF", SavedataType.Flash1M ),
		new( "BR4J", SavedataType.Flash512, GbaCartridgeDevices.Rtc ),
		new( "AR8E", SavedataType.Eeprom ),
		new( "AROP", SavedataType.Eeprom ),
		new( "BKAJ", SavedataType.Flash1M, GbaCartridgeDevices.Rtc ),
		new( "U33J", SavedataType.Eeprom, GbaCartridgeDevices.Rtc | GbaCartridgeDevices.LightSensor ),
		new( "ASLE", SavedataType.None ),
		new( "ASLF", SavedataType.None ),
		new( "AA2J", SavedataType.Eeprom ),
		new( "AA2E", SavedataType.Eeprom ),
		new( "AA2P", SavedataType.Autodetect ),
		new( "A3AJ", SavedataType.Eeprom ),
		new( "A3AE", SavedataType.Eeprom ),
		new( "A3AP", SavedataType.Eeprom ),
		new( "AX4J", SavedataType.Flash1M ),
		new( "AX4E", SavedataType.Flash1M ),
		new( "AX4P", SavedataType.Flash1M ),
		new( "ALUE", SavedataType.Eeprom ),
		new( "ALUP", SavedataType.Eeprom ),
		new( "A2YE", SavedataType.None ),
		new( "BUHJ", SavedataType.Eeprom ),
		new( "RZWJ", SavedataType.Sram, GbaCartridgeDevices.Rumble | GbaCartridgeDevices.Gyro ),
		new( "RZWE", SavedataType.Sram, GbaCartridgeDevices.Rumble | GbaCartridgeDevices.Gyro ),
		new( "RZWP", SavedataType.Sram, GbaCartridgeDevices.Rumble | GbaCartridgeDevices.Gyro ),
		new( "KYGJ", SavedataType.Eeprom, GbaCartridgeDevices.Tilt ),
		new( "KYGE", SavedataType.Eeprom, GbaCartridgeDevices.Tilt ),
		new( "KYGP", SavedataType.Eeprom, GbaCartridgeDevices.Tilt ),
		new( "TCHK", SavedataType.Eeprom ),
	];

	private static readonly uint[] KnownPokemon =
	[
		0x4881F3F8, 0x8C4D3108, 0x1F1C08FB, 0x34C9DF89,
		0xA3FDCCB1, 0xA0AEC80A, 0x1A81EEDF, 0x3B2056E9,
		0x5DC668F6, 0x73A72167, 0x84EE4776, 0x9F08064E,
		0xBB640DF7, 0xDD88761C, 0x61641576, 0xAEAC73E6,
		0xF0815EE7,
	];

	public static void Apply( Gba gba )
	{
		byte[] rom = gba.Memory.Rom;
		gba.VbaBugCompat = false;
		gba.Hardware.Devices = GbaCartridgeDevices.NoOverride;

		if ( rom.Length < 0xC0 )
			return;

		if ( IsPokemon( rom ) && Array.IndexOf( KnownPokemon, Crc32.FromBytes( rom ) ) < 0 )
		{
			gba.Savedata.ForceType( SavedataType.Flash1M );
			gba.Hardware.Devices = GbaCartridgeDevices.Rtc;
			gba.VbaBugCompat = true;
			return;
		}

		foreach ( GbaCartridgeOverride entry in Overrides )
		{
			if ( !Matches( rom, 0xAC, entry.Id ) )
				continue;

			if ( entry.SaveType != SavedataType.Autodetect )
				gba.Savedata.ForceType( entry.SaveType );

			gba.Hardware.Devices = entry.Devices;
			return;
		}

		if ( rom[0xAC] == 'F' )
			gba.Savedata.ForceType( SavedataType.Eeprom );
	}

	private static bool IsPokemon( byte[] rom )
	{
		return Matches( rom, 0x108, "pokemon red version\0" )
			|| Matches( rom, 0x108, "pokemon emerald version\0" )
			|| Matches( rom, 0xAC, "AXVE" );
	}

	private static bool Matches( byte[] rom, int offset, string text )
	{
		if ( rom.Length < offset + text.Length )
			return false;

		for ( int i = 0; i < text.Length; i++ )
		{
			if ( rom[offset + i] != text[i] )
				return false;
		}

		return true;
	}
}
