using System.Buffers.Binary;

namespace Emulotl.Gba;

internal sealed partial class GbaCheatSet
{
	private const int SwapCount = 0x30;
	private const int SwapRounds = 0x50;
	private const uint KeyInputCondition = 0x20;
	private const uint KeyInputAddress = GbaConstants.IoBase | 0x130;

	private uint _codeBreakerMaster;
	private uint _codeBreakerRandom;
	private uint[] _codeBreakerSeeds;
	private byte[] _codeBreakerSwaps;

	private bool AddCodeBreaker( uint op1, ushort op2 )
	{
		if ( _codeBreakerMaster != 0 )
			DecryptCodeBreaker( ref op1, ref op2 );

		if ( _incomplete != null )
		{
			CompleteCodeBreaker( op1, op2 );
			return true;
		}

		uint address = op1 & 0x0FFFFFFF;
		switch ( op1 >> 28 )
		{
			case 0x0:
				return true;
			case 0x1:
				return SetHook( op1 );
			case 0x2:
				Add( GbaCheatType.Or, 2, address, op2 );
				return true;
			case 0x3:
				Add( GbaCheatType.Assign, 1, address, op2 );
				return true;
			case 0x4:
				_incomplete = Add( GbaCheatType.Assign, 2, address, op2 );
				return true;
			case 0x5:
				_incomplete = Add( GbaCheatType.Assign, 2, address, op2 );
				_remainingAddresses = op2;
				return true;
			case 0x6:
				Add( GbaCheatType.And, 2, address, op2 );
				return true;
			case 0x7:
				Add( GbaCheatType.IfEqual, 2, address, op2 );
				return true;
			case 0x8:
				Add( GbaCheatType.Assign, 2, address, op2 );
				return true;
			case 0x9:
				ReseedCodeBreaker( op1, op2 );
				return true;
			case 0xA:
				Add( GbaCheatType.IfNotEqual, 2, address, op2 );
				return true;
			case 0xB:
				Add( GbaCheatType.IfGreater, 2, address, op2 );
				return true;
			case 0xC:
				Add( GbaCheatType.IfLess, 2, address, op2 );
				return true;
			case 0xD when address == KeyInputCondition:
				Add( GbaCheatType.IfNotAnd, 2, KeyInputAddress, op2 );
				return true;
			case 0xE:
				Add( GbaCheatType.Add, 2, address, op2 );
				return true;
			case 0xF:
				Add( GbaCheatType.IfAnd, 2, address, op2 );
				return true;
			default:
				return false;
		}
	}

	private void CompleteCodeBreaker( uint op1, ushort op2 )
	{
		if ( _remainingAddresses == 0 )
		{
			_incomplete.Repeat = (int)(op1 & 0xFFFF);
			_incomplete.AddressOffset = op2;
			_incomplete.OperandOffset = (int)(op1 >> 16);
			_incomplete = null;
			return;
		}

		_incomplete.Operand = SwapBytes( op1 >> 16 );
		_remainingAddresses--;
		AddToList( op1 );
		AddToList( op2 );
		_incomplete = _remainingAddresses > 0 ? Add( GbaCheatType.Assign, 2, _incomplete.Address + 2, 0 ) : null;
	}

	private void AddToList( uint value )
	{
		if ( _remainingAddresses == 0 )
			return;

		_incomplete = Add( GbaCheatType.Assign, 2, _incomplete.Address + 2, SwapBytes( value ) );
		_remainingAddresses--;
	}

	private static uint SwapBytes( uint value ) => BinaryPrimitives.ReverseEndianness( (ushort)value );

	private void DecryptCodeBreaker( ref uint op1, ref ushort op2 )
	{
		Span<byte> buffer = stackalloc byte[6];
		WriteCode( buffer, op1, op2 );
		for ( int i = SwapCount - 1; i >= 0; i-- )
		{
			int bit = GetBit( buffer, i );
			SetBit( buffer, i, GetBit( buffer, _codeBreakerSwaps[i] ) );
			SetBit( buffer, _codeBreakerSwaps[i], bit );
		}

		ReadCode( buffer, out op1, out op2 );
		WriteCode( buffer, op1 ^ _codeBreakerSeeds[0], (ushort)(op2 ^ _codeBreakerSeeds[1]) );

		byte low = (byte)_codeBreakerMaster;
		byte high = (byte)(_codeBreakerMaster >> 8);
		for ( int i = 0; i < 5; i++ )
			buffer[i] ^= (byte)(high ^ buffer[i + 1]);
		buffer[5] ^= high;

		for ( int i = 5; i > 0; i-- )
			buffer[i] ^= (byte)(low ^ buffer[i - 1]);
		buffer[0] ^= low;

		ReadCode( buffer, out op1, out op2 );
		op1 ^= _codeBreakerSeeds[2];
		op2 ^= (ushort)_codeBreakerSeeds[3];
	}

	private static void WriteCode( Span<byte> buffer, uint op1, ushort op2 )
	{
		BinaryPrimitives.WriteUInt32BigEndian( buffer, op1 );
		BinaryPrimitives.WriteUInt16BigEndian( buffer[4..], op2 );
	}

	private static void ReadCode( ReadOnlySpan<byte> buffer, out uint op1, out ushort op2 )
	{
		op1 = BinaryPrimitives.ReadUInt32BigEndian( buffer );
		op2 = BinaryPrimitives.ReadUInt16BigEndian( buffer[4..] );
	}

	private static int GetBit( ReadOnlySpan<byte> buffer, int bit ) => (buffer[bit >> 3] >> (bit & 7)) & 1;

	private static void SetBit( Span<byte> buffer, int bit, int value )
	{
		int mask = 1 << (bit & 7);
		buffer[bit >> 3] = (byte)(buffer[bit >> 3] & ~mask | (value != 0 ? mask : 0));
	}

	private void ReseedCodeBreaker( uint op1, ushort op2 )
	{
		_codeBreakerRandom = (op2 & 0xFFu) ^ 0x1111;
		_codeBreakerSwaps = new byte[SwapCount];
		for ( int i = 0; i < SwapCount; i++ )
			_codeBreakerSwaps[i] = (byte)i;

		for ( int i = 0; i < SwapRounds; i++ )
		{
			uint x = NextCodeBreakerRandom() % SwapCount;
			uint y = NextCodeBreakerRandom() % SwapCount;
			(_codeBreakerSwaps[x], _codeBreakerSwaps[y]) = (_codeBreakerSwaps[y], _codeBreakerSwaps[x]);
		}

		_codeBreakerSeeds = new uint[4];
		SpinCodeBreaker( 0x4EFAD1C3, (op1 >> 24) & 0xF );
		_codeBreakerSeeds[2] = NextCodeBreakerRandom();
		_codeBreakerSeeds[3] = NextCodeBreakerRandom();

		uint high = (uint)op2 >> 8;
		SpinCodeBreaker( high ^ 0xF254, high );
		_codeBreakerSeeds[0] = NextCodeBreakerRandom();
		_codeBreakerSeeds[1] = NextCodeBreakerRandom();

		_codeBreakerMaster = op1;
	}

	private void SpinCodeBreaker( uint state, uint count )
	{
		_codeBreakerRandom = state;
		for ( uint i = 0; i < count; i++ )
			_codeBreakerRandom = NextCodeBreakerRandom();
	}

	private uint NextCodeBreakerRandom()
	{
		uint roll = _codeBreakerRandom * 0x41C64E6D + 0x3039;
		uint roll2 = roll * 0x41C64E6D + 0x3039;
		uint roll3 = roll2 * 0x41C64E6D + 0x3039;
		_codeBreakerRandom = roll3;
		return ((roll << 14) & 0xC0000000) | ((roll2 >> 1) & 0x3FFF8000) | ((roll3 >> 16) & 0x7FFF);
	}
}
