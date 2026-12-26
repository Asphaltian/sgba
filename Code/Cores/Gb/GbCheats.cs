using System.Globalization;

namespace Emulotl.Gb;

public sealed class GbCheats( Gb gb ) : ICheatDevice
{
	private const int GameSharkLength = 8;
	private const int AnyBank = -1;
	private const int GameSharkAnyBank = 1;
	private const int CheckDigit = 7;

	private readonly record struct Patched( ushort Address, byte Value, int Bank, int Expected );

	private static readonly char[] Separators = ['+', ' ', '\t', '\r', '\n'];

	private readonly Dictionary<ushort, List<Patched>> _patches = [];

	public CheatKind Classify( string code ) => TryParse( code, [] ) ? CheatKind.Cheat : CheatKind.Unusable;

	public void Apply( IReadOnlyList<string> codes )
	{
		_patches.Clear();
		foreach ( string code in codes )
		{
			List<Patched> patches = [];
			if ( !TryParse( code, patches ) )
				continue;

			foreach ( Patched patch in patches )
			{
				if ( !_patches.TryGetValue( patch.Address, out List<Patched> shared ) )
					_patches[patch.Address] = shared = [];
				shared.Add( patch );
			}
		}
	}

	public void Patch( ushort address, ref byte value )
	{
		if ( _patches.Count == 0 || !gb.HasBooted || !_patches.TryGetValue( address, out List<Patched> patches ) )
			return;

		foreach ( Patched patch in patches )
		{
			if ( patch.Expected >= 0 && patch.Expected != value || patch.Bank != AnyBank && patch.Bank != gb.Memory.BankOf( address ) )
				continue;

			value = patch.Value;
			return;
		}
	}

	private static bool TryParse( string code, List<Patched> patches )
	{
		string[] lines = code.Split( Separators, StringSplitOptions.RemoveEmptyEntries );
		foreach ( string line in lines )
		{
			if ( !TryParseGameShark( line, out Patched patch ) && !TryParseGameGenie( line, out patch ) )
				return false;
			patches.Add( patch );
		}

		return lines.Length != 0;
	}

	private static bool TryParseGameShark( string line, out Patched patch )
	{
		patch = default;
		if ( line.Length != GameSharkLength || !TryParseHex( line, out uint code ) )
			return false;

		int bank = (int)(code >> 24);
		ushort address = (ushort)(code >> 8 & 0xFF | code << 8);
		patch = new Patched( address, (byte)(code >> 16), bank == GameSharkAnyBank ? AnyBank : bank & 0xF, -1 );
		return true;
	}

	private static bool TryParseGameGenie( string line, out Patched patch )
	{
		patch = default;
		string digits = line.Replace( "-", "" );
		if ( digits.Length is not (6 or 9) || !TryParseHex( digits[..6], out uint code ) )
			return false;

		int address = ((int)code >> 4 & 0xFFF | (int)code << 12 & 0xF000) ^ 0xF000;
		if ( address > 0x7FFF )
			return false;

		int expected = -1;
		if ( digits.Length == 9 )
		{
			if ( !TryParseHex( digits.Remove( CheckDigit, 1 )[6..], out uint encoded ) )
				return false;
			expected = (int)(encoded >> 2 | encoded << 6 & 0xFF) ^ 0xBA;
		}

		patch = new Patched( (ushort)address, (byte)(code >> 16), AnyBank, expected );
		return true;
	}

	private static bool TryParseHex( string text, out uint value ) => uint.TryParse( text, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out value );
}
