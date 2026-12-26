namespace Emulotl.Gba;

internal sealed partial class GbaCheatSet
{
	private bool AddGameShark( uint op1, uint op2 )
	{
		if ( _incomplete != null )
		{
			AddListAddress( op1 );
			AddListAddress( op2 );
			if ( _remainingAddresses == 0 )
				_incomplete = null;
			return true;
		}

		uint address = op1 & 0x0FFFFFFF;
		switch ( op1 >> 28 )
		{
			case 0x0:
				Add( GbaCheatType.Assign, 1, address, op2 );
				return true;
			case 0x1:
				Add( GbaCheatType.Assign, 2, address, op2 );
				return true;
			case 0x2:
				Add( GbaCheatType.Assign, 4, address, op2 );
				return true;
			case 0x3:
				_remainingAddresses = Math.Max( (int)(op1 & 0xFFFF) - 1, 0 );
				_incomplete = _remainingAddresses > 0 ? new GbaCheat { Operand = op2 } : null;
				return true;
			case 0x6:
				_patches.Add( new RomPatch( GbaConstants.RomBase | ((op1 & 0xFFFFFF) << 1), 2, op2 ) );
				return true;
			case 0x8 when (op1 & 0x00F00000) is 0x00100000 or 0x00200000:
				Add( GbaCheatType.IfButton, 0, 0, 0 );
				Add( GbaCheatType.Assign, (op1 & 0x00F00000) == 0x00100000 ? 1 : 2, op1 & 0x0F0FFFFF, op2 );
				return true;
			case 0xD when op1 == ReseedCode:
				Reseed( op2, GameSharkRows, GameSharkColumns );
				return true;
			case 0xD when (op2 >> 20) <= 3:
				Add( GetCondition( op2 >> 20 ), 2, address, op2 & 0xFFFF );
				return true;
			case 0xE:
				Add( GbaCheatType.IfEqual, 2, op2 & 0x0FFFFFFF, op1 & 0xFFFF ).Repeat = (int)(op1 >> 16) & 0xFF;
				return true;
			case 0xF:
				return SetHook( op1 );
			default:
				return false;
		}
	}

	private static GbaCheatType GetCondition( uint comparison ) => comparison switch
	{
		0 => GbaCheatType.IfEqual,
		1 => GbaCheatType.IfNotEqual,
		2 => GbaCheatType.IfLessOrEqual,
		_ => GbaCheatType.IfGreaterOrEqual
	};

	private void AddListAddress( uint address )
	{
		if ( _remainingAddresses == 0 )
			return;

		Add( GbaCheatType.Assign, 4, address, _incomplete.Operand );
		_remainingAddresses--;
	}

	private static int RateGameShark( uint op1, uint op2 )
	{
		if ( op2 == CheatEngineCode )
			return 0x100;

		uint address = op1 & 0x0FFFFFFF;
		return (op1 >> 28) switch
		{
			0x0 => 0x20 - Penalty( op2 & 0xFFFFFF00 ) + RateAddress( address ),
			0x1 => 0x20 - Penalty( op2 & 0xFFFF0000 ) + RateAddress( address ),
			0x2 => 0x20 + RateAddress( address ),
			0x6 => 0x20 - Penalty( op2 & 0xCFFF0000 ),
			0x8 => 0x10,
			0xD => 0x20 - Penalty( op2 & 0xFFCF0000 ) + RateAddress( address ),
			0xE => 0x20 - Penalty( op1 & 0x0F000000 ) + RateAddress( op2 ),
			0xF => 0x20 - Penalty( op2 & 0xFFFF0000 ),
			_ => -0x40
		};
	}

	private static int Penalty( uint unexpectedBits ) => unexpectedBits != 0 ? 0x10 : 0;
}
