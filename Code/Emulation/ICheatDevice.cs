namespace Emulotl;

public enum CheatKind
{
	Unusable,
	Master,
	Cheat
}

public interface ICheatDevice
{
	CheatKind Classify( string code );

	void Apply( IReadOnlyList<string> codes );
}
