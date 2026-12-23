namespace Emulotl;

public static class SystemRegistry
{
	private static Dictionary<string, SystemProfile> _byId = new( StringComparer.OrdinalIgnoreCase );

	public static IReadOnlyCollection<SystemProfile> All => [.. _byId.Values];

	public static void Register( SystemProfile profile )
	{
		ArgumentNullException.ThrowIfNull( profile );
		_byId[profile.Id] = profile;
	}

	public static SystemProfile ById( string id )
	{
		if ( id == null )
			return null;
		_byId.TryGetValue( id, out SystemProfile profile );
		return profile;
	}
}
