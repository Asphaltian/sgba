using System.Buffers.Binary;

namespace Emulotl.Gb;

public sealed class Mbc7Eeprom
{
	private const int DataOut = 1;
	private const int DataIn = 2;
	private const int Clock = 0x40;
	private const int Select = 0x80;
	private const int StartBit = 0x400;
	private const int WriteOne = 0x100;
	private const int AddressMask = 0x7F;
	private const int WordBits = 16;
	private const ushort LongBusy = 0x3FFF;
	private const ushort ShortBusy = 0xFF;

	private byte _lines;
	private int _command;
	private ushort _output;
	private int _argumentBits;
	private bool _isWritable;

	public void Reset()
	{
		_lines = DataOut;
		_command = _argumentBits = 0;
		_output = 0xFFFF;
		_isWritable = false;
	}

	public byte Read() => _lines;

	public bool Write( byte[] memory, byte value )
	{
		bool isClocked = (value & Select) != 0 && (_lines & Clock) == 0 && (value & Clock) != 0;
		_lines = (byte)(value & (DataIn | Clock | Select) | _lines & DataOut);
		return isClocked && ShiftBit( memory, (value & DataIn) != 0 );
	}

	public void DoSavestate( Savestate file )
	{
		file.Var( ref _lines );
		file.Var( ref _command );
		file.Var( ref _output );
		file.Var( ref _argumentBits );
		file.Var( ref _isWritable );
	}

	private bool ShiftBit( byte[] memory, bool bit )
	{
		_lines = (byte)(_lines & ~DataOut | _output >> WordBits - 1);
		_output = (ushort)(_output << 1 | 1);
		if ( _argumentBits != 0 )
			return ShiftArgument( memory, bit );

		_command = _command << 1 & 0x7FF | (bit ? 1 : 0);
		return (_command & StartBit) != 0 && RunCommand( memory );
	}

	private bool RunCommand( byte[] memory )
	{
		int command = _command;
		int operation = command >> 6 & 0xF;
		_command = 0;
		switch ( operation )
		{
			case >= 0x8 and <= 0xB:
				_output = BinaryPrimitives.ReadUInt16LittleEndian( memory.AsSpan( (command & AddressMask) * 2 ) );
				return false;
			case 0x3:
				_isWritable = true;
				return false;
			case 0x0:
				_isWritable = false;
				return false;
			case 0x1 or >= 0x4 and <= 0x7:
				_command = command;
				_argumentBits = WordBits;
				return Fill( memory, operation == 1, command, 0 );
			case 0x2:
				return Erase( memory, true, command, ShortBusy );
			default:
				return Erase( memory, false, command, LongBusy );
		}
	}

	private bool Erase( byte[] memory, bool isWhole, int command, ushort busy )
	{
		if ( _isWritable )
			_output = busy;
		return Fill( memory, isWhole, command, 0xFF );
	}

	private bool Fill( byte[] memory, bool isWhole, int command, byte value )
	{
		if ( !_isWritable )
			return false;

		Span<byte> target = isWhole ? memory : memory.AsSpan( (command & AddressMask) * 2, 2 );
		target.Fill( value );
		return true;
	}

	private bool ShiftArgument( byte[] memory, bool bit )
	{
		_argumentBits--;
		_lines |= DataOut;
		if ( bit )
			SetBit( memory );

		if ( _argumentBits == 0 )
		{
			_command = 0;
			_output = LongBusy;
		}

		return bit;
	}

	private void SetBit( byte[] memory )
	{
		int offset = _argumentBits >> 3;
		byte bit = (byte)(1 << (_argumentBits & 7));
		if ( (_command & WriteOne) != 0 )
		{
			memory[(_command & AddressMask) * 2 + offset] |= bit;
			return;
		}

		for ( int word = 0; word < AddressMask; word++ )
			memory[word * 2 + offset] |= bit;
	}
}
