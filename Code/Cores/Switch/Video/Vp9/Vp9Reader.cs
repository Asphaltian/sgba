using System.Buffers.Binary;
using System.IO;
using System.Numerics;

namespace Emulotl.Switch;

public sealed class Vp9Reader
{
	private const int Even = 128;
	private const int TopShift = 56;

	private byte[] _data;
	private int _next;
	private int _end;
	private ulong _value;
	private uint _range;
	private int _spare;

	public void Begin( byte[] data, int start, int size )
	{
		if ( size <= 0 || start + size > data.Length )
			throw new InvalidDataException( "The tile ended too early" );

		_data = data;
		_next = start;
		_end = start + size;
		_value = 0;
		_range = 255;
		_spare = -8;
		if ( Read( Even ) != 0 )
			throw new InvalidDataException( "The tile has no marker" );
	}

	private void Fill()
	{
		int valid = _spare + 8;
		if ( _next + sizeof( ulong ) <= _end )
		{
			_value |= BinaryPrimitives.ReadUInt64BigEndian( _data.AsSpan( _next, sizeof( ulong ) ) ) >> valid;
			_next += 63 - valid >> 3;
			_spare = (valid | TopShift) - 8;
			return;
		}

		if ( _next > _end + sizeof( ulong ) )
			throw new InvalidDataException( "The tile ended too early" );

		for ( ; valid <= TopShift; valid += 8, _next++ )
		{
			if ( _next < _end )
				_value |= (ulong)_data[_next] << TopShift - valid;
		}

		_spare = valid - 8;
	}

	public int Read( int probability )
	{
		if ( _spare < 0 )
			Fill();

		uint range = _range;
		ulong value = _value;
		uint split = 1 + ((range - 1) * (uint)probability >> 8);
		ulong limit = (ulong)split << TopShift;
		int bit = 0;
		if ( value >= limit )
		{
			value -= limit;
			range -= split;
			bit = 1;
		}
		else
		{
			range = split;
		}

		int shift = BitOperations.LeadingZeroCount( range ) - 24;
		_range = range << shift;
		_value = value << shift;
		_spare -= shift;
		return bit;
	}

	public int ReadSign() => Read( Even );

	public int ReadBits( ReadOnlySpan<byte> probabilities )
	{
		int value = 0;
		foreach ( byte probability in probabilities )
			value = value << 1 | Read( probability );
		return value;
	}
}
