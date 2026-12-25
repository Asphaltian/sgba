namespace Emulotl.Switch;

public static class ShortForms
{
	public static bool Exists( Type definition ) => definition == typeof( AtOffset<,> ) || definition == typeof( ImmValue<> );

	public static Type Make( Type definition, Type[] arguments )
	{
		if ( definition == typeof( AtOffset<,> ) && TryGetSmall( arguments[1], out Type offset ) )
			return TypeTree.Make( typeof( AtNear<,> ), arguments[0], offset );
		if ( definition == typeof( ImmValue<> ) && TryGetSmall( arguments[0], out Type value ) )
			return TypeTree.Make( typeof( NearValue<> ), value );
		return TypeTree.Make( definition, arguments );
	}

	public static Type MakePlaces( Type definition, Type[] arguments )
	{
		Type access = arguments[0];
		Type at = arguments[^1];
		Type places = definition == typeof( LoadPair<,,,,> ) ? typeof( LoadPlaces<,,,> ) : typeof( StorePlaces<,,,> );
		return TypeTree.Make( places, access, GetRegister( arguments[^3] ), GetRegister( arguments[^2] ), at );
	}

	public static Type Apply( Type type )
	{
		if ( !TypeTree.TryGet( type, out TypeTree.Node node ) )
			return type;

		Type[] arguments = Array.ConvertAll( node.Arguments, Apply );
		return Exists( node.Definition ) || !arguments.AsSpan().SequenceEqual( node.Arguments ) ? Make( node.Definition, arguments ) : type;
	}

	private static Type GetRegister( Type place )
	{
		TypeTree.TryGet( place, out TypeTree.Node node );
		return node.Arguments[0];
	}

	private static bool TryGetSmall( Type constant, out Type size )
	{
		bool isSmall = TypeTree.TryGet( constant, out TypeTree.Node node ) && node.Definition == typeof( Const1<> );
		size = isSmall ? node.Arguments[0] : null;
		return isSmall;
	}
}
