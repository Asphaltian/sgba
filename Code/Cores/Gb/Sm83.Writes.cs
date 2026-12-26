namespace Emulotl.Gb;

public sealed partial class Sm83
{
	private void Write( ushort address, byte value )
	{
		if ( (address & 0xFF80) != 0xFF00 )
			WriteAfter( 0, address, value );
		else if ( !gb.IsColor )
			WriteRegister( address, value );
		else if ( gb.IsDoubleSpeed )
			WriteRegisterDoubleSpeed( address, value );
		else
			WriteRegisterColor( address, value );
		LastAddress = address;
	}

	private void WriteAfter( int offset, ushort address, byte value )
	{
		gb.Advance( _pending + offset );
		gb.Memory.Write( address, value );
		_pending = 4 - offset;
	}

	private void WriteRegister( ushort address, byte value )
	{
		switch ( address & 0x7F )
		{
			case Register.IF:
				WriteAfter( 1, address, value );
				break;
			case Register.SCY:
				WriteAfter( -1, address, value );
				break;
			case Register.SCX:
				WriteAfter( -2, address, value );
				break;
			case Register.LCDC:
				WriteLcdc( address, value );
				break;
			case Register.STAT:
				WriteStat( address, value );
				break;
			case Register.BGP or Register.OBP0 or Register.OBP1:
				gb.Advance( _pending - 2 );
				WriteTwice( address, (byte)(value | gb.Memory.Read( address )), value, 5 );
				break;
			case Register.WX:
				gb.Advance( _pending );
				gb.Memory.Write( address, value );
				gb.Video.HasWindowJustMoved = true;
				gb.Advance( 1 );
				gb.Video.HasWindowJustMoved = false;
				_pending = 3;
				break;
			default:
				WriteAfter( 0, address, value );
				break;
		}
	}

	private void WriteRegisterColor( ushort address, byte value )
	{
		switch ( address & 0x7F )
		{
			case Register.IF or Register.LYC or Register.WX:
				WriteAfter( 1, address, value );
				break;
			case Register.BGP or Register.OBP0 or Register.OBP1:
				WriteAfter( -2, address, value );
				break;
			case Register.STAT:
				byte old = gb.Io[Register.STAT];
				gb.Advance( _pending );
				WriteTwice( address, (byte)(old & 0x40 | value & ~0x40), value, 3 );
				break;
			case Register.LCDC when (~value & gb.Io[Register.LCDC] & Lcdc.Tileset) != 0:
				gb.Advance( _pending );
				gb.Memory.Write( address, value );
				gb.Video.HasTilesetGlitch = true;
				gb.Advance( 1 );
				gb.Video.HasTilesetGlitch = false;
				_pending = 3;
				break;
			default:
				WriteAfter( 0, address, value );
				break;
		}
	}

	private void WriteRegisterDoubleSpeed( ushort address, byte value )
	{
		switch ( address & 0x7F )
		{
			case Register.IF:
				WriteAfter( 1, address, value );
				break;
			case Register.SCX:
				WriteAfter( -2, address, value );
				break;
			case Register.STAT:
				byte old = gb.Io[Register.STAT];
				gb.Advance( _pending );
				WriteTwice( address, (byte)(value & ~8 | old & 8), value, 3 );
				break;
			case Register.LCDC:
				WriteLcdcDoubleSpeed( address, value );
				break;
			default:
				WriteAfter( 0, address, value );
				break;
		}
	}

	private void WriteTwice( ushort address, byte first, byte second, int pending )
	{
		gb.Memory.Write( address, first );
		gb.Advance( 1 );
		gb.Memory.Write( address, second );
		_pending = pending;
	}

	private void WriteStat( ushort address, byte value )
	{
		gb.Advance( _pending );
		gb.Video.Sync();
		bool hidesObjectSearch = gb.Video.IsStartingObjectSearch && (gb.Io[Register.STAT] & 0x28) == 0x08;
		WriteTwice( address, hidesObjectSearch ? (byte)0xDF : (byte)0xFF, value, 3 );
	}

	private void WriteLcdc( ushort address, byte value )
	{
		byte old = gb.Memory.Read( address );
		gb.Advance( _pending - 2 );
		gb.Video.Sync();
		if ( (value & Lcdc.Objects) == 0 && gb.Video.IsFirstPixelOrFetchingObject )
			old &= unchecked((byte)~Lcdc.Objects);

		WriteTwice( address, (byte)(old | value & Lcdc.Background), value, 5 );
		if ( (old & ~value & Lcdc.Window) != 0 )
			gb.Video.CancelWindowPixel();
	}

	private void WriteLcdcDoubleSpeed( ushort address, byte value )
	{
		const int Delayed = Lcdc.Background | Lcdc.Enable;
		byte old = gb.Io[Register.LCDC];
		gb.Advance( _pending - 2 );
		gb.Memory.Write( address, (byte)(value & ~Delayed | old & Delayed) );
		gb.Video.HasTilesetGlitch = ((value ^ old) & Lcdc.Tileset) != 0;
		gb.Advance( 2 );
		gb.Video.HasTilesetGlitch = false;
		gb.Memory.Write( address, value );
		_pending = 4;
	}
}
