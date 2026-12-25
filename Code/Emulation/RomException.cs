namespace Emulotl;

public sealed class RomException( string text, string message ) : Exception( message )
{
	public string Text { get; } = text;
}
