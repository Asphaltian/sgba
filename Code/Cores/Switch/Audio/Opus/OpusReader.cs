using System.Numerics;

namespace Emulotl.Switch;

public sealed class OpusReader
{
	public const int MaximumLength = 1275;

	private const uint Top = 1u << 31;
	private const uint Bottom = Top >> 8;
	private const int ExtraBits = 7;
	private const int LaplaceBits = 15;
	private const int LaplaceTotal = 1 << LaplaceBits;
	private const int LaplaceTail = 32;

	private static readonly uint[] _fractions = [35733, 38967, 42495, 46340, 50535, 55109, 60097, 65535];

	private readonly byte[] _data = new byte[MaximumLength];
	private int _front;
	private int _back;
	private int _last;
	private int _consumed;
	private uint _value;
	private uint _scale;
	private uint _window;
	private int _windowBits;

	public int Length { get; private set; }
	public uint Range { get; private set; }

	public int Position => _consumed - BitLength( Range );
	public int Size => Length * 8;

	public int FinePosition
	{
		get
		{
			int length = BitLength( Range );
			uint top = Range >> length - 16;
			uint step = (top >> 12) - 8;
			if ( top > _fractions[step] )
				step++;
			return (_consumed << 3) - (length << 3) - (int)step;
		}
	}

	public static int BitLength( uint value ) => 32 - BitOperations.LeadingZeroCount( value );

	public void Begin( ReadOnlySpan<byte> data )
	{
		data.CopyTo( _data );
		Length = data.Length;
		_front = 0;
		_back = 0;
		_window = 0;
		_windowBits = 0;
		_consumed = 9;
		_last = NextFront();
		Range = 1u << ExtraBits;
		_value = Range - 1 - (uint)(_last >> 8 - ExtraBits);
		Normalize();
	}

	public void Trim( int count ) => Length -= count;

	public void SkipToEnd() => _consumed += Size - Position;

	public bool ReadFlag( int rarity )
	{
		uint part = Range >> rarity;
		bool isSet = _value < part;
		if ( isSet )
		{
			Range = part;
		}
		else
		{
			_value -= part;
			Range -= part;
		}

		Normalize();
		return isSet;
	}

	public int ReadSymbol( ReadOnlySpan<byte> model, int bits = 8 )
	{
		uint unit = Range >> bits;
		uint high = Range;
		int symbol = 0;
		uint low = unit * model[0];
		while ( _value < low )
		{
			high = low;
			low = unit * model[++symbol];
		}

		_value -= low;
		Range = high - low;
		Normalize();
		return symbol;
	}

	public int ReadUniform( int total )
	{
		uint limit = (uint)total - 1;
		int extra = BitLength( limit ) - 8;
		if ( extra <= 0 )
		{
			int value = Peek( total );
			Accept( value, value + 1, total );
			return value;
		}

		int groups = (int)(limit >> extra) + 1;
		int high = Peek( groups );
		Accept( high, high + 1, groups );
		uint result = (uint)high << extra | (uint)ReadBits( extra );
		return (int)Math.Min( result, limit );
	}

	public int ReadBits( int count )
	{
		while ( _windowBits < count )
		{
			_window |= (uint)NextBack() << _windowBits;
			_windowBits += 8;
		}

		uint result = _window & (1u << count) - 1;
		_window >>= count;
		_windowBits -= count;
		_consumed += count;
		return (int)result;
	}

	public int ReadLaplace( int frequency, int decay )
	{
		_scale = Range >> LaplaceBits;
		int target = LaplaceTotal - (int)Math.Min( _value / _scale + 1, LaplaceTotal );
		int low = 0;
		int value = 0;
		if ( target >= frequency )
		{
			value = 1;
			low = frequency;
			frequency = ((LaplaceTotal - LaplaceTail - frequency) * (16384 - decay) >> 15) + 1;
			while ( frequency > 1 && target >= low + 2 * frequency )
			{
				frequency *= 2;
				low += frequency;
				frequency = ((frequency - 2) * decay >> 15) + 1;
				value++;
			}

			if ( frequency <= 1 )
			{
				int distance = target - low >> 1;
				value += distance;
				low += 2 * distance;
			}

			if ( target < low + frequency )
				value = -value;
			else
				low += frequency;
		}

		Accept( low, Math.Min( low + frequency, LaplaceTotal ), LaplaceTotal );
		return value;
	}

	public int Peek( int total )
	{
		_scale = Range / (uint)total;
		return total - (int)Math.Min( _value / _scale + 1, (uint)total );
	}

	public void Accept( int low, int high, int total )
	{
		uint skipped = _scale * (uint)(total - high);
		_value -= skipped;
		Range = low > 0 ? _scale * (uint)(high - low) : Range - skipped;
		Normalize();
	}

	private void Normalize()
	{
		while ( Range <= Bottom )
		{
			int next = NextFront();
			uint symbol = (uint)(_last << 8 | next) >> 8 - ExtraBits & 0xFF;
			_last = next;
			_consumed += 8;
			Range <<= 8;
			_value = (_value << 8) + (0xFF - symbol) & Top - 1;
		}
	}

	private int NextFront() => _front < Length ? _data[_front++] : 0;

	private int NextBack() => _back < Length ? _data[Length - ++_back] : 0;
}
