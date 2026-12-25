namespace Emulotl.Switch;

public readonly record struct InterpreterPort( string Name, ScalarKind Kind, int[] Places, bool IsScreenLinear = false );

public sealed class InterpreterInterface
{
	public const int SlotSize = 4;
	public const int FirstFlat = 2;
	public const int FirstSmooth = 3;
	public const int SmoothCount = 12;
	public const int SlotCount = FirstSmooth + SmoothCount;
	public const int Unused = -1;
	public const string VertexWidth = "result.w";
	public const string PixelWidth = "input.w";

	private const string PointCoordinate = "pointCoordinate";

	public static InterpreterPort[] ComputeInputs { get; } =
	[
		new( "thread", ScalarKind.Uint, [0, 1, 2] ),
		new( "group", ScalarKind.Uint, [4, 5, 6] ),
		new( "uRecord", ScalarKind.Int, [3, 7] ),
	];

	private readonly List<InterpreterPort> _varyings = new();

	public InterpreterInterface( PipelineState state )
	{
		if ( state.Geometry is not null )
			throw new NotSupportedException( "Geometry program" );
		if ( state.Pixel is null )
			return;

		int flat = FirstFlat * SlotSize;
		int smooth = FirstSmooth * SlotSize;
		for ( int i = 0; i < TranslatedShader.UserAttributes; i++ )
		{
			int mask = state.Pixel.Inputs[i];
			if ( mask == 0 )
				continue;

			Interpolation interpolation = state.Pixel.Interpolations[i];
			if ( interpolation == Interpolation.Constant )
				_varyings.Add( new InterpreterPort( $"v{i}", ScalarKind.Uint, Place( mask, ref flat ) ) );
			else
				_varyings.Add( new InterpreterPort( $"v{i}", ScalarKind.Float, Place( mask, ref smooth ), interpolation == Interpolation.ScreenLinear ) );
		}

		if ( state.Pixel.ReadsPointCoordinate )
			_varyings.Add( new InterpreterPort( PointCoordinate, ScalarKind.Float, [smooth++, smooth++] ) );
		if ( flat > FirstSmooth * SlotSize || smooth > SlotCount * SlotSize )
			throw new NotSupportedException( "Too many varyings" );
	}

	public IEnumerable<InterpreterPort> VertexInputs =>
	[
		new( "index", ScalarKind.Uint, [0] ),
		new( "instance", ScalarKind.Uint, [1] ),
		new( "argument", ScalarKind.Uint, [2] ),
	];

	public IEnumerable<InterpreterPort> PixelInputs =>
	[
		new( "input.record", ScalarKind.Uint, [0] ),
		new( PixelWidth, ScalarKind.Float, [1] ),
		new( "isHostFront", ScalarKind.Bool, [2] ),
		new( "input.position", ScalarKind.Float, [4, 5, 6, 7] ),
		.. _varyings.Select( varying => varying with { Name = $"input.{varying.Name}" } ),
	];

	private static int[] Place( int mask, ref int next )
	{
		int[] places = new int[SlotSize];
		for ( int i = 0; i < SlotSize; i++ )
			places[i] = (mask >> i & 1) != 0 ? next++ : Unused;
		return places;
	}

	public bool TryGetOutput( string name, out InterpreterPort port )
	{
		port = name switch
		{
			"result.position" => new InterpreterPort( name, ScalarKind.Float, [0, 1, 2, 3] ),
			"result.clips" => throw new NotSupportedException( "Clip planes" ),
			_ => _varyings.Find( varying => name == $"result.{varying.Name}" ),
		};
		return port.Name is not null;
	}
}
