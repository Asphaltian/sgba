using System.Globalization;

namespace Emulotl.Gba;

internal sealed partial class GbaCheatSet
{
	public readonly record struct RomPatch( uint Address, int Width, uint Value );

	private const uint RomMask = 0x01FFFFFF;
	private const int AddressDigits = 8;

	private readonly List<GbaCheat> _cheats = [];
	private readonly List<RomPatch> _patches = [];
	private GbaCheat _incomplete;
	private int _remainingAddresses;

	public uint? Hook { get; private set; }
	public IReadOnlyList<RomPatch> Patches => _patches;
	public bool IsEmpty => _cheats.Count == 0 && _patches.Count == 0;

	public static GbaCheatSet Parse( string code, GbaCheatSet master )
	{
		GbaCheatSet set = new();
		if ( master != null )
			set.Inherit( master );

		string[] parts = code.Split( ['+', ' '], StringSplitOptions.RemoveEmptyEntries );
		for ( int i = 0; i < parts.Length; i++ )
		{
			string part = parts[i];
			bool isAdded = part.Length switch
			{
				_ when part.Contains( ':' ) => set.AddVba( part ),
				> AddressDigits => set.AddLine( part[..AddressDigits], part[AddressDigits..] ),
				_ => ++i < parts.Length && set.AddLine( part, parts[i] )
			};

			if ( !isAdded )
				return null;
		}

		return set;
	}

	private void Inherit( GbaCheatSet master )
	{
		Hook = master.Hook;
		_codeBreakerMaster = master._codeBreakerMaster;
		_codeBreakerSeeds = master._codeBreakerSeeds;
		_codeBreakerSwaps = master._codeBreakerSwaps;

		if ( master._isReseeded )
		{
			_version = master._version;
			_seeds = [.. master._seeds];
		}
	}

	private bool AddLine( string first, string second )
	{
		if ( first.Length != AddressDigits || !TryParseHex( first, out uint op1 ) || !TryParseHex( second, out uint op2 ) )
			return false;

		return second.Length switch
		{
			4 => AddCodeBreaker( op1, (ushort)op2 ),
			8 => AddEncrypted( op1, op2 ),
			_ => false
		};
	}

	private bool AddEncrypted( uint op1, uint op2 )
	{
		if ( _version == Version.Unknown )
			SetVersion( DetectVersion( op1, op2 ) );

		if ( _version is Version.GameShark or Version.ActionReplay )
			Decrypt( ref op1, ref op2, _seeds );

		return _version is Version.GameShark or Version.GameSharkRaw
			? AddGameShark( op1, op2 )
			: AddActionReplay( op1, op2 );
	}

	private bool AddVba( string line )
	{
		string[] parts = line.Split( ':' );
		if ( parts.Length != 2 || parts[0].Length != AddressDigits || parts[1].Length is not (2 or 4 or 8) )
			return false;

		if ( !TryParseHex( parts[0], out uint address ) || !TryParseHex( parts[1], out uint value ) )
			return false;

		if ( address >> 28 != 0 )
			return false;

		int width = parts[1].Length / 2;
		if ( address is >= GbaConstants.RomBase and < GbaConstants.SramBase )
			_patches.Add( new RomPatch( address, width, value ) );
		else
			Add( GbaCheatType.Assign, width, address, value );

		return true;
	}

	private GbaCheat Add( GbaCheatType type, int width, uint address, uint operand )
	{
		GbaCheat cheat = new() { Type = type, Width = width, Address = address, Operand = operand };
		_cheats.Add( cheat );
		return cheat;
	}

	private bool SetHook( uint address )
	{
		Hook ??= GbaConstants.RomBase | (address & RomMask & ~1u);
		return true;
	}

	public void Run( GbaMemory memory )
	{
		int elseIndex = 0;
		int endIndex = 0;

		for ( int i = 0; i < _cheats.Count; i++ )
		{
			GbaCheat cheat = _cheats[i];
			bool isCondition = cheat.IsCondition && cheat.Repeat > 0;
			bool holds = isCondition && cheat.Holds( memory );
			if ( !cheat.IsCondition )
				cheat.Write( memory );

			if ( elseIndex != 0 && i == elseIndex )
			{
				i = endIndex;
				endIndex = 0;
			}

			if ( isCondition && !holds )
			{
				i += cheat.Repeat;
			}
			else if ( isCondition && cheat.NegativeRepeat > 0 )
			{
				elseIndex = i + cheat.Repeat;
				endIndex = elseIndex + cheat.NegativeRepeat;
			}
		}
	}

	private static bool TryParseHex( string text, out uint value ) =>
		uint.TryParse( text, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out value );
}
