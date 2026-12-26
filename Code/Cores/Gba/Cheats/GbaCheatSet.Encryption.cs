namespace Emulotl.Gba;

internal sealed partial class GbaCheatSet
{
	private const uint CheatEngineCode = 0x001DC0DE;
	private const uint ReseedCode = 0xDEADFACE;
	private const uint Delta = 0x9E3779B9;
	private const int Rounds = 32;

	private enum Version
	{
		Unknown,
		GameShark,
		GameSharkRaw,
		ActionReplay,
		ActionReplayRaw
	}

	private Version _version;
	private uint[] _seeds;
	private bool _isReseeded;

	private void SetVersion( Version version )
	{
		_version = version;
		_seeds = [.. version is Version.GameShark or Version.GameSharkRaw ? GameSharkSeeds : ActionReplaySeeds];
	}

	private static Version DetectVersion( uint op1, uint op2 )
	{
		(uint gameShark1, uint gameShark2) = (op1, op2);
		Decrypt( ref gameShark1, ref gameShark2, GameSharkSeeds );
		(uint actionReplay1, uint actionReplay2) = (op1, op2);
		Decrypt( ref actionReplay1, ref actionReplay2, ActionReplaySeeds );

		ReadOnlySpan<(Version Version, int Score)> candidates =
		[
			(Version.GameShark, RateGameShark( gameShark1, gameShark2 )),
			(Version.ActionReplay, RateActionReplay( actionReplay1, actionReplay2 )),
			(Version.GameSharkRaw, RateGameShark( op1, op2 )),
			(Version.ActionReplayRaw, RateActionReplay( op1, op2 ))
		];

		(Version Version, int Score) best = candidates[0];
		foreach ( (Version Version, int Score) candidate in candidates )
		{
			if ( candidate.Score > best.Score )
				best = candidate;
		}

		return best.Version;
	}

	private static void Decrypt( ref uint op1, ref uint op2, uint[] seeds )
	{
		uint sum = unchecked( Delta * Rounds );
		for ( int i = 0; i < Rounds; i++ )
		{
			op2 -= ((op1 << 4) + seeds[2]) ^ (op1 + sum) ^ ((op1 >> 5) + seeds[3]);
			op1 -= ((op2 << 4) + seeds[0]) ^ (op2 + sum) ^ ((op2 >> 5) + seeds[1]);
			sum -= Delta;
		}
	}

	private void Reseed( uint parameters, byte[] rows, byte[] columns )
	{
		uint row = (parameters >> 8) & 0xFF;
		uint column = parameters & 0xFF;
		for ( uint y = 0; y < 4; y++ )
		{
			for ( uint x = 0; x < 4; x++ )
				_seeds[y] = (_seeds[y] << 8) | (byte)(rows[(row + x) & 0xFF] + columns[(column + y) & 0xFF]);
		}

		_isReseeded = true;
	}

	private static int RateAddress( uint address )
	{
		uint offset = address & 0x00FFFFFF;
		return (address >> 24) switch
		{
			0x0 => -0x80,
			0x2 => offset > GbaConstants.EwramSize ? -0x40 : 0x20,
			0x3 => offset > GbaConstants.IwramSize ? -0x40 : 0x20,
			0x4 => offset > GbaConstants.IoSize ? -0x80 : 0x10,
			0x5 => offset > GbaConstants.PaletteSize ? -0x80 : -0x8,
			0x6 => offset > GbaConstants.VramSize ? -0x80 : -0x8,
			0x7 => offset > GbaConstants.OamSize ? -0x80 : -0x8,
			>= 0x8 and <= 0xD => -0x8,
			0xE or 0xF => offset > GbaConstants.Flash512Size ? -0x80 : -0x8,
			_ => -0xC0
		};
	}
}
