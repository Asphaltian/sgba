namespace Emulotl.Switch;

public static class FlagFusion
{
	public static void Apply( Inst[] insts, Type[] types, int writer, int end )
	{
		Type flag = null;
		int readers = 0;
		for ( int i = writer + 1; i < end; i++ )
		{
			if ( !insts[i].ReadsFlags )
				continue;

			Type condition = Find( types[i] );
			if ( condition == null || flag != null && flag != condition )
				return;

			flag = condition;
			readers++;
		}

		if ( flag == null || Test( types[writer], flag ) is not { } test )
			return;

		if ( readers == 1 && writer == insts.Length - 2 && insts[^1].Flow == Flow.Conditional )
		{
			types[^1] = Replace( types[^1], flag, test );
			types[writer] = typeof( Nothing );
			return;
		}

		types[writer] = TypeTree.Make( typeof( Decide<> ), test );
		for ( int i = writer + 1; i < end; i++ )
		{
			if ( insts[i].ReadsFlags )
				types[i] = Replace( types[i], flag, typeof( Decided ) );
		}
	}

	private static int ConditionIndex( Type definition )
	{
		if ( definition == typeof( Unless<> ) || definition == typeof( Decide<> ) )
			return 0;
		if ( definition == typeof( Select<,,,,,,> ) || definition == typeof( FloatSelect<,,,,> ) || definition == typeof( FloatTestIf<,,,,> ) )
			return 1;
		if ( definition == typeof( DifferenceTestIf<,,,,,> ) || definition == typeof( FloatsTestIf<,,,,,> ) )
			return 1;
		return definition == typeof( CompareIf<,,,,,> ) ? 2 : -1;
	}

	private static Type Find( Type type )
	{
		while ( TypeTree.TryGet( type, out TypeTree.Node node ) )
		{
			int index = ConditionIndex( node.Definition );
			if ( index < 0 )
				return null;
			type = node.Arguments[index];
		}

		return type.IsAssignableTo( typeof( IFlagCondition ) ) ? type : null;
	}

	private static Type Replace( Type type, Type flag, Type test )
	{
		if ( type == flag )
			return test;

		TypeTree.TryGet( type, out TypeTree.Node node );
		Type[] arguments = [.. node.Arguments];
		int index = ConditionIndex( node.Definition );
		arguments[index] = Replace( arguments[index], flag, test );
		return TypeTree.Make( node.Definition, arguments );
	}

	private static Type Test( Type type, Type flag )
	{
		if ( !TypeTree.TryGet( type, out TypeTree.Node node ) )
			return null;

		Type[] a = node.Arguments;
		Type definition = node.Definition;
		if ( definition == typeof( Sub<,,,,> ) )
			return TypeTree.Make( typeof( DifferenceTest<,,,,> ), a[0], a[2], a[3], a[4], flag );
		if ( definition == typeof( Add<,,,,> ) && (flag == typeof( Equal ) || flag == typeof( Negative )) )
			return TypeTree.Make( typeof( SumTest<,,,,> ), a[0], a[2], a[3], a[4], flag );
		if ( definition == typeof( Logic<,,,,,> ) )
			return TypeTree.Make( typeof( LogicTest<,,,,,> ), a[0], a[1], a[3], a[4], a[5], flag );
		if ( definition == typeof( FloatTestFlags<,,> ) )
			return TypeTree.Make( typeof( FloatsTest<,,,> ), a[0], a[1], a[2], flag );
		if ( definition == typeof( CompareIf<,,,,,> ) && a[1] == typeof( Yes ) )
			return TypeTree.Make( typeof( DifferenceTestIf<,,,,,> ), a[0], a[2], a[3], a[4], a[5], flag );
		return definition == typeof( FloatTestIf<,,,,> ) ? TypeTree.Make( typeof( FloatsTestIf<,,,,,> ), a[0], a[1], a[2], a[3], a[4], flag ) : null;
	}
}
