namespace Emulotl.Gb;

public sealed partial class GbMemory
{
	private const byte Unmapped = 0xFF;

	private byte ReadRegister( int register )
	{
		if ( IsVideoRegister( register ) )
			gb.Video.Sync();

		byte value = gb.Io[register];
		switch ( register )
		{
			case Register.IF:
				return (byte)(value | 0xE0);
			case Register.TAC:
				return (byte)(value | 0xF8);
			case Register.STAT:
				return (byte)(value | 0x80);
			case Register.JOYP:
				return gb.Joypad.Read();
			case Register.TIMA:
				return gb.Timer.IsReloading ? (byte)0 : value;
			case Register.DIV:
				return (byte)(gb.Timer.Divider >> 8);
			case Register.TMA or Register.SC or Register.SB or (>= Register.LCDC and < Register.KEY0):
				return value;
			case >= Register.NR10 and <= Register.WaveEnd:
				return gb.Audio.Read( register );
		}

		return gb.IsColor ? ReadColorRegister( register ) : register == Register.BANK ? ReadBootState() : Unmapped;
	}

	private byte ReadColorRegister( int register )
	{
		byte value = gb.Io[register];
		switch ( register )
		{
			case Register.BANK:
				return ReadBootState();
			case Register.OPRI:
				return (byte)(value | 0xFE);
			case Register.PCM12:
				return gb.Audio.ReadLevels( 0 );
			case Register.PCM34:
				return gb.Audio.ReadLevels( 2 );
			case Register.VBK:
				return (byte)(gb.Video.Bank | 0xFE);
			case Register.BGPI or Register.OBPI:
				return (byte)(value | 0x40);
			case Register.BGPD or Register.OBPD:
				return gb.IsColorMode || !gb.HasBooted ? gb.Video.ReadPalette( register ) : Unmapped;
			case Register.PSWX or Register.PSWY:
				return value;
			case Register.PGB:
				return (byte)(value | 0x8F);
		}

		if ( !gb.IsColorMode )
			return Unmapped;

		return register switch
		{
			Register.HDMA5 => gb.Dma.ReadBlockState(),
			Register.SVBK or Register.PSW => value,
			Register.KEY1 => (byte)(value & 0x7F | (gb.IsDoubleSpeed ? 0xFE : 0x7E)),
			Register.RP => gb.Infrared.Read(),
			_ => Unmapped
		};
	}

	private static bool IsVideoRegister( int register )
	{
		return register is Register.IF or >= Register.LCDC and < Register.KEY0 or >= Register.HDMA1 and <= Register.HDMA5 or >= Register.BGPI and <= Register.OPRI;
	}

	private byte ReadBootState() => (byte)(gb.HasBooted ? 0xFF : 0xFE);

	private void WriteRegister( int register, byte value )
	{
		if ( IsVideoRegister( register ) )
			gb.Video.Sync();

		switch ( register )
		{
			case Register.IF or Register.SB:
				gb.Io[register] = value;
				break;
			case >= Register.LCDC and < Register.KEY0 and not Register.DMA:
				gb.Video.WriteRegister( register, value );
				break;
			case Register.DMA:
				gb.Dma.Start( value );
				break;
			case Register.TIMA or Register.TMA or Register.TAC or Register.DIV:
				gb.Timer.Write( register, value );
				break;
			case Register.JOYP:
				gb.Joypad.Write( value );
				break;
			case Register.SC:
				gb.Serial.WriteControl( value );
				break;
			case Register.BANK:
				gb.HasBooted |= (value & 1) != 0;
				break;
			case >= Register.NR10 and <= Register.WaveEnd:
				gb.Audio.Write( register, value );
				break;
			default:
				if ( gb.IsColor )
					WriteColorRegister( register, value );
				break;
		}
	}

	private void WriteColorRegister( int register, byte value )
	{
		switch ( register )
		{
			case >= Register.PSWX and <= Register.PGB or Register.BGPI or Register.OBPI or Register.RP:
				gb.Io[register] = value;
				break;
			case Register.OPRI:
				gb.Video.WritePriorityMode( value );
				break;
			case Register.KEY0 when !gb.HasBooted:
				gb.IsColorMode = (value & 0xC) == 0;
				gb.Io[register] = value;
				break;
			case Register.SVBK when gb.IsColorMode || !gb.HasBooted:
				_ramBank = Math.Max( value & 7, 1 );
				gb.Io[register] = (byte)(value | 0xF8);
				break;
			case Register.VBK when gb.IsColorMode:
				gb.Video.Bank = value & 1;
				break;
			case Register.BGPD or Register.OBPD when gb.IsColorMode || !gb.HasBooted:
				gb.Video.WritePalette( register, value );
				break;
			case Register.KEY1 when gb.IsColorMode:
				gb.Io[register] = value;
				break;
			case >= Register.HDMA1 and <= Register.HDMA5 when gb.IsColorMode:
				gb.Dma.WriteBlockRegister( register, value );
				break;
		}
	}
}
