using System.Buffers.Binary;
using System.Numerics;

namespace Emulotl.Switch;

public sealed class Host1x( Nvdec nvdec, Vic vic )
{
	private const int IncrementPoint = 0x00;
	private const int MethodIndex = 0x10;
	private const int MethodValue = 0x11;
	private const int ModuleRegisters = 0x12;

	private enum ClassId
	{
		Host = 0x01,
		Vic = 0x5D,
		Nvdec = 0xF0,
	}

	private readonly uint[] _registers = new uint[ModuleRegisters];
	private List<uint> _reached;
	private ClassId _class;
	private int _mask;
	private int _count;
	private int _offset;
	private bool _isIncrementing;

	public void Execute( ReadOnlySpan<byte> words, List<uint> reached )
	{
		_reached = reached;
		for ( ; words.Length >= sizeof( uint ); words = words[sizeof( uint )..] )
			Step( BinaryPrimitives.ReadUInt32LittleEndian( words ) );
	}

	private void Step( uint word )
	{
		if ( _mask != 0 )
		{
			int index = BitOperations.TrailingZeroCount( _mask );
			_mask &= _mask - 1;
			Write( _offset + index, word );
			return;
		}

		if ( _count > 0 )
		{
			_count--;
			Write( _offset, word );
			if ( _isIncrementing )
				_offset++;
			return;
		}

		_offset = (int)(word >> 16 & 0xFFF);
		uint operation = word >> 28;
		switch ( operation )
		{
			case 0:
				_mask = (int)(word & 0x3F);
				_class = (ClassId)(word >> 6 & 0x3FF);
				break;
			case 1:
			case 2:
				_count = (int)(word & 0xFFFF);
				_isIncrementing = operation == 1;
				break;
			case 3:
				_mask = (int)(word & 0xFFFF);
				break;
			case 4:
				Write( _offset, word & 0xFFF );
				break;
			default:
				EmuLog.Write( LogCategory.Hardware, LogLevel.Stub, $"Host1x has no operation {operation}" );
				break;
		}
	}

	private void Write( int register, uint value )
	{
		if ( _class == ClassId.Host || register >= ModuleRegisters )
			return;

		_registers[register] = value;
		if ( register == IncrementPoint )
			_reached.Add( value & 0xFF );
		else if ( register == MethodValue )
			WriteMethod( (int)_registers[MethodIndex], value );
	}

	private void WriteMethod( int method, uint value )
	{
		switch ( _class )
		{
			case ClassId.Nvdec:
				nvdec.Write( method, value );
				break;
			case ClassId.Vic:
				vic.Write( method, value );
				break;
			default:
				EmuLog.Write( LogCategory.Hardware, LogLevel.Stub, $"Host1x has no class 0x{(int)_class:X}" );
				break;
		}
	}
}
