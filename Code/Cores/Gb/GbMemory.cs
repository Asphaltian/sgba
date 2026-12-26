namespace Emulotl.Gb;

public sealed partial class GbMemory( Gb gb ) : IMemoryBus
{
	private const int ColorRamSize = 0x8000;
	private const int RamSize = 0x2000;
	private const int ColorBootRomEnd = 0x900;

	public enum Bus
	{
		Main,
		Ram,
		Video
	}

	private readonly byte[] _ram = new byte[ColorRamSize];
	private readonly byte[] _highRam = new byte[0x7F];
	private byte[] _bootRom;
	private int _ramBank;
	private bool _isBusOpen;

	public void Reset()
	{
		_ramBank = 1;
		_isBusOpen = false;
		_bootRom = GbBootRom.Read( gb.IsColor );
		for ( int i = 0; i < _ram.Length; i++ )
			_ram[i] = gb.IsColor ? gb.NextRandom() : (i & 0x100) != 0 ? RandomBits( 2, true ) : RandomBits( 2, false );
		for ( int i = 0; i < _highRam.Length; i++ )
			_highRam[i] = gb.IsColor ? gb.NextRandom() : RandomBits( 3, (i & 1) == 0 );
		ResetWave();
		gb.Io[Register.DMA] = gb.Io[Register.OBP0] = gb.Io[Register.OBP1] = (byte)(gb.IsColor ? 0 : 0xFF);
	}

	public byte RandomBits( int count, bool isSparse )
	{
		byte value = gb.NextRandom();
		for ( int i = 1; i < count; i++ )
			value = isSparse ? (byte)(value & gb.NextRandom()) : (byte)(value | gb.NextRandom());
		return value;
	}

	public byte Read8( uint address ) => ReadMapped( (ushort)address );

	public ushort Read16( uint address ) => (ushort)(Read8( address ) | Read8( address + 1 ) << 8);

	public uint Read32( uint address ) => Read16( address ) | (uint)Read16( address + 2 ) << 16;

	public void Write8( uint address, byte value ) => Write( (ushort)address, value );

	public void Write16( uint address, ushort value )
	{
		Write8( address, (byte)value );
		Write8( address + 1, (byte)(value >> 8) );
	}

	public void Write32( uint address, uint value )
	{
		Write16( address, (ushort)value );
		Write16( address + 2, (ushort)(value >> 16) );
	}

	public byte Read( ushort address )
	{
		if ( gb.Dma.IsUsing( address ) )
		{
			if ( gb.IsColor && BusOf( address ) == Bus.Main && gb.Dma.Source >= 0xE000 )
				return 0xFF;
			address = IsRedirectedToRam( address ) ? RedirectToRam( address ) : (ushort)(gb.Dma.Source - 1);
		}

		byte value = ReadMapped( address );
		gb.Cheats.Patch( address, ref value );
		if ( BusOf( address ) != Bus.Main || address >= 0xFF00 )
			return value;

		if ( _isBusOpen )
			_isBusOpen = false;
		else
			gb.DriveDataBus( value );
		return value;
	}

	public void Write( ushort address, byte value )
	{
		if ( BusOf( address ) == Bus.Main && address < 0xFF00 )
			gb.DriveDataBus( value );

		if ( gb.Dma.IsUsing( address ) && !WriteDuringDma( ref address, value ) )
			return;

		WriteMapped( address, value );
	}

	public Bus BusOf( ushort address )
	{
		if ( address is >= 0x8000 and < 0xA000 )
			return Bus.Video;
		return gb.IsColor && address >= 0xC000 ? Bus.Ram : Bus.Main;
	}

	public int BankOf( ushort address ) => address switch
	{
		< 0xC000 => gb.Cartridge.BankOf( address ),
		>= 0xD000 and < 0xE000 => _ramBank,
		_ => 0
	};

	public byte ReadOpenBus()
	{
		_isBusOpen = true;
		return gb.DataBus;
	}

	public void DoSavestate( Savestate file )
	{
		file.Section( "MEMO" );
		file.VarArray( _ram );
		file.VarArray( _highRam );
		file.Var( ref _ramBank );
	}

	private void ResetWave()
	{
		if ( gb.IsColor )
			return;

		for ( int i = 0; i < 15; i++ )
			gb.Io[Register.WaveStart + i] = RandomBits( 3, (i & 1) != 0 );
	}

	private bool IsRedirectedToRam( ushort address ) => gb.IsColor && address >= 0xC000 && gb.Dma.Source is (< 0xC000 or >= 0xE000);

	private ushort RedirectToRam( ushort address ) => (ushort)(gb.Dma.Source - 1 & 0x1000 | address & 0xFFF | 0xC000);

	private bool WriteDuringDma( ref ushort address, byte value )
	{
		ushort source = gb.Dma.Source;
		if ( gb.IsColor && BusOf( address ) == Bus.Main && source >= 0xE000 )
			return false;

		if ( IsRedirectedToRam( address ) )
		{
			address = RedirectToRam( address );
			return true;
		}

		address = (ushort)(source - 1);
		if ( !gb.IsColor && address < 0xA000 )
			return true;

		if ( address < 0xA000 )
			gb.Dma.OverwriteLast( 0 );
		else if ( !gb.IsColor )
			gb.Dma.OverwriteLast( (byte)(gb.Dma.Last & value) );
		return gb.IsColor && address < 0xA000;
	}

	private byte ReadMapped( ushort address ) => (address >> 12) switch
	{
		< 0x4 => ReadRom( address ),
		< 0x8 => gb.Cartridge.ReadRom( address ),
		< 0xA => gb.Video.ReadVram( address ),
		< 0xC => gb.Cartridge.ReadRam( address ),
		0xC or 0xE => _ram[address & 0x0FFF],
		0xD => _ram[address & 0x0FFF | _ramBank << 12],
		_ => ReadHigh( address )
	};

	private void WriteMapped( ushort address, byte value )
	{
		switch ( address >> 12 )
		{
			case < 0x8:
				gb.Cartridge.WriteRom( address, value );
				break;
			case < 0xA:
				gb.Video.WriteVram( address, value );
				break;
			case < 0xC:
				gb.Cartridge.WriteRam( address, value );
				break;
			case 0xC or 0xE:
				_ram[address & 0x0FFF] = value;
				break;
			case 0xD:
				_ram[address & 0x0FFF | _ramBank << 12] = value;
				break;
			default:
				WriteHigh( address, value );
				break;
		}
	}

	private byte ReadRom( ushort address )
	{
		bool isBootRom = address < 0x100 || gb.IsColor && address is >= 0x200 and < ColorBootRomEnd;
		return isBootRom && !gb.HasBooted ? _bootRom[address] : gb.Cartridge.ReadFixedRom( address );
	}

	private byte ReadHigh( ushort address ) => address switch
	{
		< 0xFE00 => _ram[address & 0x0FFF | _ramBank << 12],
		< 0xFF00 => gb.Video.ReadOam( address ),
		< 0xFF80 => ReadRegister( address & 0x7F ),
		0xFFFF => gb.InterruptEnable,
		_ => _highRam[address - 0xFF80]
	};

	private void WriteHigh( ushort address, byte value )
	{
		switch ( address )
		{
			case < 0xFE00:
				_ram[address & 0x0FFF | _ramBank << 12] = value;
				break;
			case < 0xFF00:
				gb.Video.WriteOam( address, value );
				break;
			case < 0xFF80:
				WriteRegister( address & 0x7F, value );
				break;
			case 0xFFFF:
				gb.Video.Sync();
				gb.InterruptEnable = value;
				break;
			default:
				_highRam[address - 0xFF80] = value;
				break;
		}
	}
}
