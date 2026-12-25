namespace Emulotl.Switch;

public sealed class HomebrewProgram( string fileName, byte[] data ) : IProgram
{
	public string SaveName => fileName;

	public byte[] CodeId => new NroImage( data ).Id.ToArray();

	public long MemorySize => 1 << 30;

	public ulong ProgramId => 0;

	public IFileContent Files => null;

	public byte[] Control => [];

	public void Start( SwitchConsole console )
	{
		console.Card.AddProgram( $"{HomebrewLoader.CardFolder}/{fileName}", data );
		HomebrewLoader.Start( console.Kernel, new NroImage( data ), fileName );
	}
}
