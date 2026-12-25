using System.Buffers.Binary;

namespace Emulotl.Switch;

public sealed class InlineTransfer( GpuChannel channel )
{
	public const int LaunchMethod = 0x6C;
	public const int DataMethod = 0x6D;

	private const int First = 0x60;

	private byte[] _data = new byte[0x1000];
	private int _size;
	private int _filled;
	private int _lineSize;
	private int _lineCount;
	private ulong _address;
	private int _x;
	private int _y;
	private BlockLayout _layout;

	public void Launch( uint[] registers, uint value )
	{
		_lineSize = (int)registers[First];
		_lineCount = (int)registers[First + 1];
		_address = (ulong)(registers[First + 2] & 0xFF) << 32 | registers[First + 3];
		_filled = 0;
		_size = (_lineSize + 3 & ~3) * _lineCount;
		if ( _data.Length < _size )
			_data = new byte[_size];

		bool isLinear = (value & 1) != 0;
		_x = isLinear ? 0 : (int)(registers[First + 10] & 0xFFFFF);
		_y = isLinear ? 0 : (int)(registers[First + 11] & 0xFFFF);
		uint block = registers[First + 5];
		int height = (int)registers[First + 7];
		_layout = isLinear
			? new BlockLayout( (int)registers[First + 4], height )
			: new BlockLayout( (int)registers[First + 6], height, (int)(block >> 4 & 15), (int)(block >> 8 & 15) );
	}

	public void Write( uint value )
	{
		if ( _filled >= _size )
			return;

		BinaryPrimitives.WriteUInt32LittleEndian( _data.AsSpan( _filled ), value );
		_filled += 4;
		if ( _filled == _size )
			Finish();
	}

	public void WriteMany( ReadOnlySpan<uint> values )
	{
		foreach ( uint value in values )
			Write( value );
	}

	private void Finish()
	{
		if ( _layout.IsLinear && _lineCount == 1 )
		{
			channel.Memory.Write( _address, _data.AsSpan( 0, _lineSize ) );
			return;
		}

		for ( int line = 0; line < _lineCount; line++ )
			channel.WriteRow( _address, _layout, _x, _y + line, 0, _data.AsSpan( line * (_lineSize + 3 & ~3), _lineSize ) );
	}
}
