namespace Emulotl.Gba;

internal enum GbaCheatType
{
	Assign,
	AssignIndirect,
	And,
	Add,
	Or,
	IfEqual,
	IfNotEqual,
	IfLess,
	IfGreater,
	IfLessOrEqual,
	IfGreaterOrEqual,
	IfBelow,
	IfAbove,
	IfAnd,
	IfNotAnd,
	IfButton,
	Never
}

internal sealed class GbaCheat
{
	public GbaCheatType Type;
	public int Width;
	public uint Address;
	public uint Operand;
	public int Repeat = 1;
	public int NegativeRepeat;
	public int AddressOffset;
	public int OperandOffset;

	public bool IsCondition => Type >= GbaCheatType.IfEqual;

	public bool Holds( GbaMemory memory )
	{
		if ( Type is GbaCheatType.IfButton or GbaCheatType.Never )
			return false;

		uint value = Read( memory, Address );
		return Type switch
		{
			GbaCheatType.IfEqual => value == Operand,
			GbaCheatType.IfNotEqual => value != Operand,
			GbaCheatType.IfLess => (int)value < (int)Operand,
			GbaCheatType.IfGreater => (int)value > (int)Operand,
			GbaCheatType.IfLessOrEqual => (int)value <= (int)Operand,
			GbaCheatType.IfGreaterOrEqual => (int)value >= (int)Operand,
			GbaCheatType.IfBelow => value < Operand,
			GbaCheatType.IfAbove => value > Operand,
			GbaCheatType.IfAnd => (value & Operand) != 0,
			GbaCheatType.IfNotAnd => (value & Operand) == 0,
			_ => true
		};
	}

	public void Write( GbaMemory memory )
	{
		uint address = Address;
		uint operand = Operand;

		for ( int i = 0; i < Repeat; i++ )
		{
			if ( Type == GbaCheatType.AssignIndirect )
				address = memory.Load32( address ) + (uint)AddressOffset;

			uint value = Type switch
			{
				GbaCheatType.And => Read( memory, address ) & operand,
				GbaCheatType.Add => Read( memory, address ) + operand,
				GbaCheatType.Or => Read( memory, address ) | operand,
				_ => operand
			};

			Store( memory, address, value );
			address += (uint)AddressOffset;
			operand += (uint)OperandOffset;
		}
	}

	private uint Read( GbaMemory memory, uint address ) => Width switch
	{
		1 => memory.Load8( address ),
		2 => memory.Load16( address ),
		_ => memory.Load32( address )
	};

	private void Store( GbaMemory memory, uint address, uint value )
	{
		switch ( Width )
		{
			case 1: memory.Store8( address, (byte)value ); break;
			case 2: memory.Store16( address, (ushort)value ); break;
			case 4: memory.Store32( address, value ); break;
		}
	}
}
