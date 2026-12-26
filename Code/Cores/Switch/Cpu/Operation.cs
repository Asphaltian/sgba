using System.Runtime.CompilerServices;
using static System.Runtime.CompilerServices.MethodImplOptions;

namespace Emulotl.Switch;

public abstract class Operation
{
	public Type Type { get; private set; }
	public bool IsShared { get; private set; }
	public int Weight { get; private set; }

	public abstract void Run( ArmThread t, ref Inst i );

	[SkipHotload]
	private static Dictionary<Type, Operation> _known = new();

	[SkipHotload]
	private static readonly Dictionary<Type, int> _weights = new()
	{
		[typeof( LoadQuadPair<,,,> )] = 8,
		[typeof( StoreQuadPair<,,,> )] = 8,
		[typeof( LoadQuad<,,> )] = 4,
		[typeof( StoreQuad<,,> )] = 4,
		[typeof( LoadPair<,,,,> )] = 4,
		[typeof( StorePair<,,,> )] = 4,
		[typeof( LoadVectorPair<,,,> )] = 4,
		[typeof( StoreVectorPair<,,,> )] = 4,
		[typeof( Load<,,,,> )] = 2,
		[typeof( LoadAcquire<,,> )] = 2,
		[typeof( Store<,,> )] = 2,
		[typeof( StoreRelease<,,> )] = 2,
		[typeof( LoadVector<,,> )] = 2,
		[typeof( StoreVector<,,> )] = 2,
		[typeof( LoadOneLane<,,,,> )] = 2,
		[typeof( FloatMulAdd4<,,,,,,> )] = 2,
		[typeof( Lengthen<,,,,,,> )] = 6,
		[typeof( LengthenShift<,,,,,> )] = 3,
		[typeof( Widen<,,,,,,> )] = 4,
		[typeof( NarrowHigh<,,,,,,> )] = 4,
		[typeof( NarrowShift<,,,,,,,,,> )] = 4,
		[typeof( PairLong<,,,,,> )] = 4,
		[typeof( Permute<,,,,,> )] = 3,
		[typeof( Pairwise<,,,,,> )] = 4,
		[typeof( PairwiseAdd<,,,> )] = 6,
	};

	public static Operation Get( Type type )
	{
		lock ( _known )
		{
			if ( _known.TryGetValue( type, out Operation operation ) )
				return operation;

			operation = TypeLibrary.GetType( typeof( Operation<> ) ).CreateGeneric<Operation>( [type] );
			operation.Type = type;
			operation.IsShared = ShouldShare( type );
			operation.Weight = operation.IsShared ? 1 : Weigh( type );
			_known[type] = operation;
			return operation;
		}
	}

	private static int Weigh( Type type )
	{
		if ( !TypeTree.TryGet( type, out TypeTree.Node node ) )
			return 1;

		Type definition = node.Definition;
		if ( definition == typeof( EachFloat<,,,,,> ) )
			return node.Arguments[2] == typeof( Shape128 ) ? 6 : 3;
		if ( definition == typeof( Each<,,,,,> ) )
			return node.Arguments[2] == typeof( Scalar ) || node.Arguments[0].IsAssignableTo( typeof( IWordElement ) ) ? 3 : 6;
		return _weights.GetValueOrDefault( definition, 1 );
	}

	private static bool ShouldShare( Type type )
	{
		if ( type.IsAssignableTo( typeof( IShared ) ) )
			return true;

		if ( !TypeTree.TryGet( type, out TypeTree.Node node ) || node.Arguments.Length == 0 || node.Arguments[0].IsAssignableTo( typeof( IWordElement ) ) )
			return false;

		return node.Definition == typeof( Pairwise<,,,,,> )
			|| node.Definition == typeof( Each<,,,,,> ) && node.Arguments[2] != typeof( Scalar ) && (node.Arguments[1] == typeof( LaneB ) || node.Arguments[1] == typeof( LaneH ));
	}
}

public sealed class Operation<T> : Operation where T : struct, IOp
{
	[MethodImpl( AggressiveOptimization )]
	public override void Run( ArmThread t, ref Inst i )
	{
		ref Frame frame = ref t.Operands;
		frame.Imm = i.Imm;
		frame.Imm2 = i.Imm2;
		frame.D = i.D;
		frame.N = i.N;
		frame.M = i.M;
		frame.A = i.A;
		T.Run( t, t.X, t.V, ref frame );
	}
}
