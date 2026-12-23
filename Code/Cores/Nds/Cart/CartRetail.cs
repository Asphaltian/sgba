namespace Emulotl.Nds;

public class CartRetail : CartCommon
{
	private readonly NdsSaveData Save;
	private readonly int SRAMType;

	protected readonly byte[] SRAM;
	protected readonly uint SRAMLength;

	private uint SRAMPos;
	private byte SRAMCmd;

	protected uint SRAMAddr;
	protected byte SRAMStatus;

	private uint SRAMSaveLen;

	public CartRetail( byte[] rom, uint chipid, bool badDSiDump, uint savememtype, NdsSaveData save ) : base( rom, chipid, badDSiDump )
	{
		if ( savememtype > 10 )
			savememtype = 0;

		SRAMType = savememtype switch
		{
			1 => 1,
			2 or 3 or 4 => 2,
			5 or 6 or 7 => 3,
			8 or 9 or 10 => 4,
			_ => 0,
		};

		Save = save;
		Save.Setup( SRAMLengths[savememtype], SRAMType );
		SRAM = Save.Data;
		SRAMLength = (uint)SRAM.Length;
	}

	private static int[] SRAMLengths =>
	[
		0,
		512,
		8192, 65536, 128 * 1024,
		256 * 1024, 512 * 1024, 1024 * 1024,
		8192 * 1024, 16384 * 1024, 65536 * 1024
	];

	public override void Reset()
	{
		base.Reset();

		SRAMPos = 0;
		SRAMCmd = 0;
		SRAMAddr = 0;
		SRAMStatus = 0;
		SRAMSaveLen = 0;
	}

	protected void WriteSave() => Save.MarkDirty();

	public override void SPISelect() => SRAMPos = 0;

	public override void SPIRelease()
	{
		if ( (SRAMStatus & (1 << 1)) == 0 || SRAMSaveLen == 0 )
			return;

		WriteSave();

		SRAMStatus = (byte)(SRAMStatus & ~(1 << 1));
		SRAMSaveLen = 0;
	}

	public override byte SPITransmitReceive( byte val )
	{
		if ( SRAMType == 0 ) return 0;

		byte ret = 0xFF;

		if ( SRAMPos == 0 )
		{
			switch ( val )
			{
				case 0x04:
					SRAMStatus = (byte)(SRAMStatus & ~(1 << 1));
					return 0;

				case 0x06:
					SRAMStatus |= 1 << 1;
					return 0;

				default:
					SRAMCmd = val;
					SRAMAddr = 0;
					break;
			}
		}
		else
		{
			ret = SRAMType switch
			{
				1 => SRAMWrite_EEPROMTiny( val ),
				2 => SRAMWrite_EEPROM( val ),
				3 => SRAMWrite_FLASH( val ),
				_ => 0xFF,
			};
		}

		SRAMPos++;
		return ret;
	}

	private byte SRAMWrite_EEPROMTiny( byte val )
	{
		switch ( SRAMCmd )
		{
			case 0x01:
				if ( SRAMPos == 1 )
					SRAMStatus = (byte)((SRAMStatus & 0x01) | (val & 0x0C));
				return 0;

			case 0x05:
				return (byte)(SRAMStatus | 0xF0);

			case 0x02:
			case 0x0A:
				if ( SRAMPos < 2 )
				{
					SRAMAddr = val;
					SRAMSaveLen = 0;
				}
				else
				{
					if ( (SRAMStatus & (1 << 1)) != 0 )
					{
						SRAM[(SRAMAddr + (SRAMCmd == 0x0A ? 0x100u : 0)) & 0x1FF] = val;
						SRAMSaveLen++;
					}
					SRAMAddr++;
				}
				return 0;

			case 0x03:
			case 0x0B:
				if ( SRAMPos < 2 )
				{
					SRAMAddr = val;
					return 0;
				}
				else
				{
					byte ret = SRAM[(SRAMAddr + (SRAMCmd == 0x0B ? 0x100u : 0)) & 0x1FF];
					SRAMAddr++;
					return ret;
				}

			case 0x9F:
				return 0xFF;

			default:
				return 0xFF;
		}
	}
	private byte SRAMWrite_EEPROM( byte val )
	{
		uint addrsize = 2;
		if ( SRAMLength > 65536 ) addrsize++;

		switch ( SRAMCmd )
		{
			case 0x01:
				if ( SRAMPos == 1 )
					SRAMStatus = (byte)((SRAMStatus & 0x01) | (val & 0x0C));
				return 0;

			case 0x05:
				return SRAMStatus;

			case 0x02:
				if ( SRAMPos <= addrsize )
				{
					SRAMAddr <<= 8;
					SRAMAddr |= val;
					SRAMSaveLen = 0;
				}
				else
				{
					if ( (SRAMStatus & (1 << 1)) != 0 )
					{
						SRAM[SRAMAddr & (SRAMLength - 1)] = val;
						SRAMSaveLen++;
					}
					SRAMAddr++;
				}
				return 0;

			case 0x03:
				if ( SRAMPos <= addrsize )
				{
					SRAMAddr <<= 8;
					SRAMAddr |= val;
					return 0;
				}
				else
				{
					byte ret = SRAM[SRAMAddr & (SRAMLength - 1)];
					SRAMAddr++;
					return ret;
				}

			case 0x9F:
				return 0xFF;

			default:
				return 0xFF;
		}
	}
	private byte SRAMWrite_FLASH( byte val )
	{
		switch ( SRAMCmd )
		{
			case 0x05:
				return SRAMStatus;

			case 0x02:
				if ( SRAMPos <= 3 )
				{
					SRAMAddr <<= 8;
					SRAMAddr |= val;
					SRAMSaveLen = 0;
				}
				else
				{
					if ( (SRAMStatus & (1 << 1)) != 0 )
					{
						SRAM[SRAMAddr & (SRAMLength - 1)] = 0;
						SRAMSaveLen++;
					}
					SRAMAddr++;
				}
				return 0;

			case 0x03:
				if ( SRAMPos <= 3 )
				{
					SRAMAddr <<= 8;
					SRAMAddr |= val;
					return 0;
				}
				else
				{
					byte ret = SRAM[SRAMAddr & (SRAMLength - 1)];
					SRAMAddr++;
					return ret;
				}

			case 0x0A:
				if ( SRAMPos <= 3 )
				{
					SRAMAddr <<= 8;
					SRAMAddr |= val;
					SRAMSaveLen = 0;
				}
				else
				{
					if ( (SRAMStatus & (1 << 1)) != 0 )
					{
						SRAM[SRAMAddr & (SRAMLength - 1)] = val;
						SRAMSaveLen++;
					}
					SRAMAddr++;
				}
				return 0;

			case 0x0B:
				if ( SRAMPos <= 3 )
				{
					SRAMAddr <<= 8;
					SRAMAddr |= val;
					return 0;
				}
				else if ( SRAMPos == 4 )
				{
					return 0;
				}
				else
				{
					byte ret = SRAM[SRAMAddr & (SRAMLength - 1)];
					SRAMAddr++;
					return ret;
				}

			case 0x9F:
				return 0xFF;

			case 0xD8:
				if ( SRAMPos <= 3 )
				{
					SRAMAddr <<= 8;
					SRAMAddr |= val;
					SRAMSaveLen = 0;
				}
				if ( SRAMPos == 3 && (SRAMStatus & (1 << 1)) != 0 )
				{
					for ( uint i = 0; i < 0x10000; i++ )
					{
						SRAM[SRAMAddr & (SRAMLength - 1)] = 0;
						SRAMAddr++;
					}
					SRAMSaveLen = 0x10000;
				}
				return 0;

			case 0xDB:
				if ( SRAMPos <= 3 )
				{
					SRAMAddr <<= 8;
					SRAMAddr |= val;
					SRAMSaveLen = 0;
				}
				if ( SRAMPos == 3 && (SRAMStatus & (1 << 1)) != 0 )
				{
					for ( uint i = 0; i < 0x100; i++ )
					{
						SRAM[SRAMAddr & (SRAMLength - 1)] = 0;
						SRAMAddr++;
					}
					SRAMSaveLen = 0x100;
				}
				return 0;

			default:
				return 0xFF;
		}
	}

	public override void DoSavestate( Savestate file )
	{
		base.DoSavestate( file );

		file.VarArray( SRAM );
		file.Var( ref SRAMPos );
		file.Var( ref SRAMCmd );
		file.Var( ref SRAMAddr );
		file.Var( ref SRAMStatus );
		file.Var( ref SRAMSaveLen );

		if ( !file.Saving )
			WriteSave();
	}
}
