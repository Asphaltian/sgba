using System.Collections.Concurrent;

namespace Emulotl.Switch;

public static class TypeTree
{
	public readonly record struct Node( Type Definition, Type[] Arguments )
	{
		public bool Equals( Node other ) => Definition == other.Definition && Arguments.AsSpan().SequenceEqual( other.Arguments );

		public override int GetHashCode()
		{
			HashCode hash = new();
			hash.Add( Definition );
			foreach ( Type argument in Arguments )
				hash.Add( argument );
			return hash.ToHashCode();
		}
	}

	public static readonly Type[] Both = [typeof( Both1<,> ), typeof( Both2<,> ), typeof( Both3<,> ), typeof( Both4<,> ), typeof( Both5<,> ), typeof( Both6<,> ), typeof( Both7<,> )];
	public static readonly Type[] AllOf = [typeof( AllOf1<,> ), typeof( AllOf2<,> ), typeof( AllOf3<,> ), typeof( AllOf4<,> ), typeof( AllOf5<,> )];

	[SkipHotload]
	private static ConcurrentDictionary<Type, Node> _nodes = new();

	[SkipHotload]
	private static ConcurrentDictionary<Node, Type> _types = new();

	[SkipHotload]
	private static object[] _locks = Enumerable.Range( 0, 64 ).Select( _ => new object() ).ToArray();

	public static Type Make( Type definition, params Type[] arguments )
	{
		Node node = new( definition, arguments );
		if ( _types.TryGetValue( node, out Type type ) )
			return type;

		lock ( _locks[node.GetHashCode() & 63] )
		{
			if ( _types.TryGetValue( node, out type ) )
				return type;

			type = TypeLibrary.GetType( definition ).MakeGenericType( arguments );
			FillCache( type );
			_nodes.TryAdd( type, node );
			_types.TryAdd( node, type );
			return type;
		}
	}

	public static T Create<T>( Type definition, params Type[] arguments )
	{
		Make( definition, arguments );
		return TypeLibrary.GetType( definition ).CreateGeneric<T>( arguments );
	}

	private static void FillCache( Type type ) => Type.GetTypeCode( type );

	public static bool TryGet( Type type, out Node node ) => _nodes.TryGetValue( type, out node );

	public static Type Balance( Type[] definitions, Type empty, List<Type> parts )
	{
		if ( parts.Count == 0 )
			return empty;

		for ( int level = 0; parts.Count > 1; level++ )
			parts = parts.Chunk( 2 ).Select( pair => pair.Length == 2 ? Make( definitions[level], pair[0], pair[1] ) : pair[0] ).ToList();
		return parts[0];
	}
}
