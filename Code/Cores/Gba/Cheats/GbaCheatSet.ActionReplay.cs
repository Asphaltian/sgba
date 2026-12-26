namespace Emulotl.Gba;

internal sealed partial class GbaCheatSet
{
	private const uint ConditionMask = 0x38000000;
	private const uint WidthMask = 0x06000000;
	private const uint ActionMask = 0xC0000000;
	private const uint WideMask = 0x01000000;

	private int _block = -1;
	private uint? _incompletePatch;

	private bool AddActionReplay( uint op1, uint op2 )
	{
		if ( _incompletePatch is { } patch )
		{
			_patches.Add( new RomPatch( patch, 2, op1 ) );
			_incompletePatch = null;
			return true;
		}

		if ( _incomplete != null )
		{
			CompleteActionReplay( op1, op2 );
			return true;
		}

		if ( op2 == CheatEngineCode )
			return true;

		if ( op1 == 0 )
			return AddSpecial( op2 );

		if ( op1 == ReseedCode )
		{
			Reseed( op2, ActionReplayRows, ActionReplayColumns );
			return true;
		}

		if ( op1 >> 24 == 0xC4 )
			return SetHook( op1 );

		if ( op1 >> 25 == 0x63 )
		{
			int ioWidth = (op1 & WideMask) != 0 ? 4 : 2;
			Add( GbaCheatType.Assign, ioWidth, GbaConstants.IoBase | (op1 & 0x00FFFFFF), op2 & GetWidthMask( ioWidth ) );
			return true;
		}

		if ( (op1 & ConditionMask) != 0 )
			return AddCondition( op1, op2 );

		return (op1 & WideMask) == 0 && AddWrite( op1, op2 );
	}

	private void CompleteActionReplay( uint op1, uint op2 )
	{
		_incomplete.Operand = op1 & GetWidthMask( _incomplete.Width );
		if ( _cheats.Count < 2 || _cheats[^2].Type != GbaCheatType.IfButton )
		{
			_incomplete.OperandOffset = (int)(op2 >> 24);
			_incomplete.Repeat = (int)(op2 >> 16) & 0xFF;
			_incomplete.AddressOffset = (int)(op2 & 0xFFFF) * _incomplete.Width;
		}

		_incomplete = null;
	}

	private bool AddWrite( uint op1, uint op2 )
	{
		int width = GetWidth( op1 );
		if ( width > 4 )
			return false;

		int count = width < 4 ? (int)(op2 >> (width * 8)) : 0;
		uint operand = op2 & GetWidthMask( width );
		uint address = GetAddress( op1 );
		switch ( op1 & ActionMask )
		{
			case 0x00000000:
				GbaCheat fill = Add( GbaCheatType.Assign, width, address, operand );
				fill.AddressOffset = width;
				fill.Repeat = count + 1;
				return true;
			case 0x40000000:
				Add( GbaCheatType.AssignIndirect, width, address, operand ).AddressOffset = count * width;
				return true;
			case 0x80000000:
				Add( GbaCheatType.Add, width, address, operand );
				return true;
			default:
				return false;
		}
	}

	private bool AddCondition( uint op1, uint op2 )
	{
		int width = GetWidth( op1 );
		GbaCheatType type = width > 4 ? GbaCheatType.Never : ((op1 & ConditionMask) >> 27) switch
		{
			1 => GbaCheatType.IfEqual,
			2 => GbaCheatType.IfNotEqual,
			3 => GbaCheatType.IfLess,
			4 => GbaCheatType.IfGreater,
			5 => GbaCheatType.IfBelow,
			6 => GbaCheatType.IfAbove,
			_ => GbaCheatType.IfAnd
		};

		uint action = op1 & ActionMask;
		if ( action == 0xC0000000 )
			return false;

		if ( action == 0x80000000 )
			EndBlock();

		GbaCheat condition = Add( type, width, GetAddress( op1 ), op2 & GetWidthMask( width ) );
		if ( action == 0x40000000 )
		{
			condition.Repeat = 2;
		}
		else if ( action == 0x80000000 )
		{
			condition.Repeat = 0;
			_block = _cheats.Count - 1;
		}

		return true;
	}

	private bool AddSpecial( uint op2 )
	{
		uint address = GetAddress( op2 );
		switch ( op2 >> 24 )
		{
			case 0x10 or 0x12 or 0x14:
				Add( GbaCheatType.IfButton, 0, 0, 0 );
				_incomplete = Add( GbaCheatType.Assign, GetWidth( op2 ), address, 0 );
				return true;
			case 0x18 or 0x1A or 0x1C or 0x1E:
				_incompletePatch = GbaConstants.RomBase | ((op2 & 0xFFFFFF) << 1);
				return true;
			case 0x40:
				EndBlock();
				return true;
			case 0x60:
				if ( _block >= 0 )
					_cheats[_block].Repeat = _cheats.Count - _block - 1;
				return true;
			case 0x80 or 0x82 or 0x84:
				_incomplete = Add( GbaCheatType.Assign, GetWidth( op2 ), address, 0 );
				return true;
			default:
				return op2 == 0;
		}
	}

	private void EndBlock()
	{
		if ( _block < 0 )
			return;

		GbaCheat block = _cheats[_block];
		int size = _cheats.Count - _block - 1;
		if ( block.Repeat != 0 )
			block.NegativeRepeat = size - block.Repeat;
		else
			block.Repeat = size;
		_block = -1;
	}

	private static uint GetAddress( uint code ) => (code & 0xFFFFF) | ((code << 4) & 0x0F000000);

	private static int GetWidth( uint code ) => 1 << (int)((code & WidthMask) >> 25);

	private static uint GetWidthMask( int width ) => width >= 4 ? uint.MaxValue : (1u << (width * 8)) - 1;

	private static int RateActionReplay( uint op1, uint op2 )
	{
		if ( op2 == CheatEngineCode || (op1 == ReseedCode && (op2 & 0xFFFF0000) == 0) )
			return 0x100;

		if ( op1 == 0 )
			return RateSpecial( op2 );

		int expectedBits = (int)((op1 & WidthMask) >> 22);
		int penalty = Penalty( op2 >> expectedBits );
		if ( (op1 & ConditionMask) != 0 )
			return expectedBits >= 24 ? 0 : 0x20 - penalty;

		uint action = op1 & ActionMask;
		if ( action == 0xC0000000 )
			return 0x20;

		if ( (op1 & WideMask) != 0 )
			return 0;

		return 0x20 - (action == 0x80000000 ? penalty : 0) + RateAddress( GetAddress( op1 ) );
	}

	private static int RateSpecial( uint op2 ) => ((op2 & 0xFE000000) >> 24) switch
	{
		0x80 or 0x82 or 0x84 => 0x40 + RateAddress( GetAddress( op2 ) ),
		0x18 or 0x1A or 0x1C or 0x1E => 0x40,
		0x00 or 0x08 or 0x10 or 0x12 or 0x14 or 0x40 or 0x60 => (op2 & WideMask) != 0 ? 0 : 0x40,
		_ => 0
	};
}
