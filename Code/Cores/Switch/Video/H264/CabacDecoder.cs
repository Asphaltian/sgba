using System.Buffers.Binary;
using System.IO;
using System.Numerics;

namespace Emulotl.Switch;

public sealed class CabacDecoder
{
	private const int ContextCount = 1024;
	private const int FirstBits = 9;

	private readonly byte[] _states = new byte[ContextCount];
	private byte[] _data;
	private int _next;
	private uint _range;
	private ulong _window;
	private int _spare;

	public int Position => _next * 8 - _spare;

	public void Begin( byte[] data, int position )
	{
		_data = data;
		_next = position >> 3;
		_range = 510;
		_window = 0;
		_spare = -FirstBits;
		Fill();
	}

	public void ResetContexts( int set, int quantizer )
	{
		ReadOnlySpan<sbyte> initial = CabacTables.InitialContexts.AsSpan( set * ContextCount * 2, ContextCount * 2 );
		for ( int i = 0; i < ContextCount; i++ )
		{
			int state = Math.Clamp( (initial[i * 2] * quantizer >> 4) + initial[i * 2 + 1], 1, 126 );
			_states[i] = (byte)(state <= 63 ? 63 - state << 1 : state - 64 << 1 | 1);
		}
	}

	private void Fill()
	{
		if ( _next + 4 > _data.Length )
			throw new InvalidDataException( "The slice ended too early" );

		_window = _window << 32 | BinaryPrimitives.ReadUInt32BigEndian( _data.AsSpan( _next, 4 ) );
		_next += 4;
		_spare += 32;
	}

	public int Decode( int context )
	{
		int state = _states[context];
		uint low = CabacTables.LowRanges[(state >> 1) * 4 + (int)(_range >> 6 & 3)];
		uint range = _range - low;
		ulong limit = (ulong)range << _spare;
		int value = state & 1;
		if ( _window < limit )
		{
			if ( state < 124 )
				_states[context] = (byte)(state + 2);
			if ( range >= 256 )
			{
				_range = range;
				return value;
			}

			_range = range << 1;
			_spare--;
		}
		else
		{
			_window -= limit;
			int shift = BitOperations.LeadingZeroCount( low ) - 23;
			_range = low << shift;
			_spare -= shift;
			_states[context] = (byte)(CabacTables.NextLowStates[state >> 1] << 1 | (state < 2 ? value ^ 1 : value));
			value ^= 1;
		}

		if ( _spare < 8 )
			Fill();
		return value;
	}

	public int DecodeBypass()
	{
		_spare--;
		ulong limit = (ulong)_range << _spare;
		int value = 0;
		if ( _window >= limit )
		{
			_window -= limit;
			value = 1;
		}

		if ( _spare < 8 )
			Fill();
		return value;
	}

	public bool DecodeEnd()
	{
		_range -= 2;
		ulong limit = (ulong)_range << _spare;
		if ( _window >= limit )
			return true;

		if ( _range < 256 )
		{
			_range <<= 1;
			_spare--;
			if ( _spare < 8 )
				Fill();
		}

		return false;
	}
}
