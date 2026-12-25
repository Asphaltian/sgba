namespace Emulotl.Switch;

public sealed class KeySet
{
	private const string FilePath = "roms/prod.keys";

	private readonly Dictionary<string, byte[]> _keys = new( StringComparer.OrdinalIgnoreCase );

	public KeySet( string text )
	{
		foreach ( string line in text.Split( '\n' ) )
		{
			int separator = line.IndexOf( '=' );
			if ( separator < 0 )
				continue;

			string value = line[(separator + 1)..].Trim();
			if ( value.Length > 0 && value.Length % 2 == 0 && value.All( char.IsAsciiHexDigit ) )
				_keys[line[..separator].Trim()] = Convert.FromHexString( value );
		}
	}

	public static KeySet Open( BaseFileSystem files )
		=> files.FileExists( FilePath ) ? new KeySet( files.ReadAllText( FilePath ) ) : throw new RomException( "#error.keys_missing", $"{FilePath} is missing" );

	public byte[] Get( string name )
		=> _keys.TryGetValue( name, out byte[] key ) ? key : throw new RomException( "#error.keys_unusable", $"The key file has no {name}" );
}
