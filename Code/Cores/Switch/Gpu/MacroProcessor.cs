namespace Emulotl.Switch;

public sealed class MacroProcessor
{
	private const int MacroCount = 0x80;
	private const int CodeSize = 0x10000;
	private const int StepLimit = 0x1000000;
	private const int IndirectDrawSize = 31;
	private const ulong IndirectDrawHash = 0xCAE2DBC4ECA9387C;
	private const ulong HashStart = 0xCBF29CE484222325;
	private const ulong HashFactor = 0x100000001B3;

	private readonly uint[] _code = new uint[CodeSize];
	private readonly int[] _starts = new int[MacroCount];
	private readonly uint[] _registers = new uint[8];
	private readonly List<uint> _arguments = new();
	private readonly List<ulong> _addresses = new();
	private readonly bool?[] _areIndirectDraws = new bool?[MacroCount];
	private int _nextArgument;
	private int _codePointer;
	private int _startPointer;
	private int _address;
	private int _step;
	private bool _carry;

	public void SetCodePointer( uint value ) => _codePointer = (int)(value % CodeSize);

	public void SetStartPointer( uint value ) => _startPointer = (int)(value % MacroCount);

	public void LoadCode( uint value )
	{
		_code[_codePointer] = value;
		_codePointer = (_codePointer + 1) % CodeSize;
		Array.Clear( _areIndirectDraws );
	}

	public void LoadStart( uint value )
	{
		_starts[_startPointer] = (int)(value % CodeSize);
		_areIndirectDraws[_startPointer] = null;
		_startPointer = (_startPointer + 1) % MacroCount;
	}

	public void Begin( uint argument, ulong address )
	{
		_arguments.Clear();
		_addresses.Clear();
		Push( argument, address );
	}

	public void Push( uint argument, ulong address )
	{
		_arguments.Add( argument );
		_addresses.Add( address );
	}

	public ulong GetAddress( int argument ) => argument < _addresses.Count ? _addresses[argument] : 0;

	public void Replace( int argument, uint value ) => _arguments[argument] = value;

	public bool IsIndirectDraw( int index ) => _areIndirectDraws[index] ??= GetHash( _starts[index], IndirectDrawSize ) == IndirectDrawHash;

	private ulong GetHash( int start, int size )
	{
		ulong hash = HashStart;
		for ( int i = 0; i < size; i++ )
			hash = (hash ^ _code[(start + i) % CodeSize]) * HashFactor;
		return hash;
	}

	public void Run( int index, GpuEngine engine )
	{
		if ( _arguments.Count == 0 )
			return;

		Array.Clear( _registers );
		_registers[1] = _arguments[0];
		_nextArgument = 1;
		_address = 0;
		_step = 0;
		_carry = false;

		int at = _starts[index];
		int target = -1;
		bool isLast = false;
		for ( int step = 0; step < StepLimit; step++ )
		{
			uint op = _code[at % CodeSize];
			int next = target >= 0 ? target : at + 1;
			bool isDelaySlot = target >= 0;
			target = -1;
			bool isExit = (op & 0x80) != 0 && !isDelaySlot;
			if ( (op & 7) == 7 )
			{
				bool isTaken = (GetSource( op, 11 ) != 0) == ((op & 0x10) != 0);
				if ( isTaken )
				{
					int destination = at + ((int)op >> 14);
					isExit = false;
					if ( (op & 0x20) != 0 )
						next = destination;
					else
						target = destination;
				}
			}
			else
			{
				Assign( op, Compute( op, engine ), engine );
			}

			if ( isLast )
				break;
			isLast = isExit;
			at = next;
		}

		_arguments.Clear();
	}

	private uint GetSource( uint op, int shift ) => _registers[op >> shift & 7];

	private uint Fetch() => _nextArgument < _arguments.Count ? _arguments[_nextArgument++] : 0;

	private void SetAddress( uint value )
	{
		_address = (int)(value & 0xFFF);
		_step = (int)(value >> 12 & 0x3F);
	}

	private void Send( uint value, GpuEngine engine )
	{
		if ( _address < GpuEngine.MethodCount )
			engine.Write( _address, value );
		_address = _address + _step & 0xFFF;
	}

	private void SetResult( uint op, uint value )
	{
		uint register = op >> 8 & 7;
		if ( register != 0 )
			_registers[register] = value;
	}

	private void Assign( uint op, uint result, GpuEngine engine )
	{
		switch ( op >> 4 & 7 )
		{
			case 0:
				SetResult( op, Fetch() );
				break;
			case 1:
				SetResult( op, result );
				break;
			case 2:
				SetResult( op, result );
				SetAddress( result );
				break;
			case 3:
				SetResult( op, Fetch() );
				Send( result, engine );
				break;
			case 4:
				SetResult( op, result );
				Send( result, engine );
				break;
			case 5:
				SetResult( op, Fetch() );
				SetAddress( result );
				break;
			case 6:
				SetResult( op, result );
				SetAddress( result );
				Send( Fetch(), engine );
				break;
			default:
				SetResult( op, result );
				SetAddress( result );
				Send( result >> 12 & 0x3F, engine );
				break;
		}
	}

	private uint Compute( uint op, GpuEngine engine )
	{
		uint a = GetSource( op, 11 );
		uint b = GetSource( op, 14 );
		uint immediate = (uint)((int)op >> 14);
		int sourceBit = (int)(op >> 17 & 31);
		uint mask = (1u << (int)(op >> 22 & 31)) - 1;
		int targetBit = (int)(op >> 27);
		switch ( op & 7 )
		{
			case 0:
				return Calculate( op >> 17 & 31, a, b );
			case 1:
				return a + immediate;
			case 2:
				return a & ~(mask << targetBit) | (b >> sourceBit & mask) << targetBit;
			case 3:
				return (b >> (int)a & mask) << targetBit;
			case 4:
				return (b >> sourceBit & mask) << (int)a;
			default:
				uint method = a + immediate;
				return method < GpuEngine.MethodCount ? engine.Read( (int)method ) : 0;
		}
	}

	private uint Calculate( uint operation, uint a, uint b )
	{
		ulong wide;
		switch ( operation )
		{
			case 0:
				wide = (ulong)a + b;
				break;
			case 1:
				wide = (ulong)a + b + (_carry ? 1u : 0);
				break;
			case 2:
				wide = (ulong)a + ~b + 1;
				break;
			case 3:
				wide = (ulong)a + ~b + (_carry ? 1u : 0);
				break;
			case 8:
				return a ^ b;
			case 9:
				return a | b;
			case 10:
				return a & b;
			case 11:
				return a & ~b;
			case 12:
				return ~(a & b);
			default:
				return 0;
		}

		_carry = wide > uint.MaxValue;
		return (uint)wide;
	}
}
