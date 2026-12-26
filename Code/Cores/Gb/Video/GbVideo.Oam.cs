using System.Buffers.Binary;

namespace Emulotl.Gb;

public sealed partial class GbVideo
{
	private const int RowSize = 8;
	private const int LastRow = OamSize - RowSize;

	public byte ReadOamByte( int address )
	{
		if ( address < OamSize )
			return Oam[address];
		return gb.IsColor ? (byte)(address & 0xF0 | address >> 4) : (byte)0;
	}

	public byte ReadOam( ushort address )
	{
		Sync();
		int offset = address & 0xFF;
		if ( _isOamWriteBlocked && !gb.IsColor )
		{
			CorruptOnRead();
			return 0xFF;
		}

		if ( gb.Dma.BlocksOam )
			return 0xFF;
		if ( !_isOamReadBlocked )
			return ReadOamByte( offset );

		if ( !gb.IsColor && offset < OamSize )
			CorruptOnBlockedRead( offset );
		return 0xFF;
	}

	public void WriteOam( ushort address, byte value )
	{
		Sync();
		int offset = address & 0xFF;
		if ( _isOamWriteBlocked )
		{
			CorruptOam( address );
			return;
		}

		if ( gb.Dma.IsActive )
			return;

		if ( offset >= OamSize )
		{
			if ( !gb.IsColor && _searchedRow == 0 )
				Oam[offset & 7] = value;
			return;
		}

		if ( !gb.IsColor && _searchedRow == OamSize )
			CorruptWrittenRow( offset );
		Oam[offset] = value;
		if ( !gb.IsColor && _searchedRow == 0 )
			CorruptFirstRow( offset );
	}

	public void CorruptOam( ushort address )
	{
		if ( gb.IsColor || address is < 0xFE00 or >= 0xFF00 )
			return;

		Sync();
		if ( _searchedRow is < RowSize or >= OamSize )
			return;

		SetWord( _searchedRow, Glitch( Word( _searchedRow ), Word( _searchedRow - 8 ), Word( _searchedRow - 4 ) ) );
		Array.Copy( Oam, _searchedRow - 6, Oam, _searchedRow + 2, 6 );
	}

	private void CorruptOnRead()
	{
		int row = _searchedRow;
		if ( row is < RowSize or >= OamSize )
			return;

		switch ( row & 0x18 )
		{
			case 0x10 when row < LastRow:
				SetWord( row - 8, GlitchSecondRow( Word( row - 16 ), Word( row - 8 ), Word( row ), Word( row - 4 ) ) );
				CopyRow( row - 8, row - 16 );
				break;
			case 0x00 when row < LastRow:
				SetWord( row - 8, row == 0x40 ? GlitchMiddleRow( row ) : GlitchFourthRow( row ) );
				CopyRow( row - 8, row - 16 );
				CopyRow( row - 8, row - 32 );
				break;
			case 0x08 or 0x18:
				ushort word = GlitchRead( Word( row ), Word( row - 8 ), Word( row - 4 ) );
				SetWord( row, word );
				SetWord( row - 8, word );
				break;
		}

		CopyRow( row - 8, row );
		if ( row == 0x80 )
			CopyRow( row, 0 );
	}

	private void CorruptOnBlockedRead( int offset )
	{
		int row = offset & 0xF8;
		if ( _searchedRow == 0 )
		{
			ushort word = GlitchRead( Word( 0 ), Word( row ), Word( offset & 0xFE ) );
			SetWord( 0, word );
			SetWord( row, word );
			Array.Copy( Oam, row + 2, Oam, 2, 6 );
		}
		else if ( _searchedRow == OamSize )
		{
			CorruptLastRow( offset );
			CopyRow( LastRow, row );
		}
	}

	private void CorruptLastRow( int offset )
	{
		int target = LastRow | offset & 6;
		ushort middle = Word( LastRow + 4 );
		ushort old = Word( target );
		switch ( offset & 6 )
		{
			case 0 or 2:
				ushort read = Word( offset & 0xFE );
				SetWord( target, (ushort)(middle & old | middle & read | old & read) );
				break;
			case 6:
				SetWord( target, GlitchRead( middle, old, Word( offset & 0xF8 ) ) );
				break;
		}
	}

	private void CorruptWrittenRow( int offset )
	{
		int row = offset & 0xF8;
		for ( int i = 0; i < RowSize; i++ )
		{
			byte last = Oam[LastRow + i];
			Oam[row + i] = (i & 6) != (offset & 6) ? last : (byte)Glitch( Oam[row + i], Oam[LastRow + 4], last );
		}
	}

	private void CorruptFirstRow( int offset )
	{
		int row = offset & 0xF8;
		SetWord( 0, Glitch( Word( 0 ), Word( row ), Word( offset & 0xFE ) ) );
		Array.Copy( Oam, row + 2, Oam, 2, 6 );
	}

	private ushort GlitchFourthRow( int row )
	{
		int a = Word( row );
		int b = Word( row - 4 );
		int c = Word( row - 8 );
		int d = Word( row - 16 );
		int e = Word( row - 32 );
		return (ushort)(row switch
		{
			0x20 => c & (a | b | d | e) | a & b & d & e,
			0x60 => c & (a | b | d | e) | b & d & e,
			_ => c | a & b & d & e
		});
	}

	private ushort GlitchMiddleRow( int row )
	{
		int b = Word( row );
		int c = Word( row - 4 );
		int d = Word( row - 6 );
		int e = Word( row - 8 );
		int f = Word( row - 14 );
		int g = Word( row - 16 );
		int h = Word( row - 32 );
		return (ushort)(e & (h | g | ~d & f | c | b) | c & g & h);
	}

	private static ushort Glitch( int a, int b, int c ) => (ushort)((a ^ c) & (b ^ c) ^ c);

	private static ushort GlitchRead( int a, int b, int c ) => (ushort)(b | a & c);

	private static ushort GlitchSecondRow( int a, int b, int c, int d ) => (ushort)(b & (a | c | d) | a & c & d);

	private ushort Word( int offset ) => BinaryPrimitives.ReadUInt16LittleEndian( Oam.AsSpan( offset ) );

	private void SetWord( int offset, ushort value ) => BinaryPrimitives.WriteUInt16LittleEndian( Oam.AsSpan( offset ), value );

	private void CopyRow( int from, int to ) => Array.Copy( Oam, from, Oam, to, RowSize );
}
