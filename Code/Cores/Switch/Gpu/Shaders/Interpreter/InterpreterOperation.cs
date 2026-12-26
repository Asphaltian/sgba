namespace Emulotl.Switch;

public enum ScalarKind : byte
{
	Bool,
	Int,
	Uint,
	Float,
}

public readonly record struct ScalarGroup( ScalarKind Kind, int Size );

public sealed class InterpreterOperation
{
	public const string Move = "=";
	public const string Select = "?";
	public const string Jump = "goto";
	public const string JumpIfZero = "ifz";
	public const string JumpIfSet = "ifnz";
	public const string Discard = "discard";
	public const string Color = "COLOR";
	public const string Import = "import";
	public const string Export = "export";
	public const string LoadLocal = "local[]";
	public const string StoreLocal = "local[]=";
	public const string StoreHeap = "Heap[]=";
	public const string End = "return";

	public const int SimpleOperands = 3;
	public const int WideOperands = 8;
	public const int WideResult = 4;

	private const string Kinds = "biuf";

	public static InterpreterOperation[] All { get; } = Number( [.. DescribeFlow(), .. DescribeArithmetic(), .. DescribeFunctions(), .. DescribeTextures()] );
	public static int WideStart => All.Count( operation => !operation.IsWide );

	private static readonly ILookup<string, InterpreterOperation> _byName = All.ToLookup( operation => operation.Name );

	public string Name { get; }
	public ScalarGroup? Result { get; }
	public ScalarGroup[] Arguments { get; }
	public string Text { get; }
	public int Code { get; private set; }
	public bool IsWide { get; }
	public ShaderStage? Stage { get; init; }

	private InterpreterOperation( string name, string signature, string text = null )
	{
		string[] sides = signature.Split( '>' );
		Name = name;
		Arguments = sides[0].Split( ' ', StringSplitOptions.RemoveEmptyEntries ).Select( Parse ).ToArray();
		Result = sides.Length > 1 ? Parse( sides[1] ) : null;
		IsWide = Result?.Size > 1 || Arguments.Sum( argument => argument.Size ) > SimpleOperands;
		Text = text ?? $"{name}( {string.Join( ", ", Arguments.Select( ( _, i ) => $"{{{i}}}" ) )} )";
	}

	public bool IsScalar => Arguments.All( argument => argument.Size == 1 );
	public bool IsPure => Result is not null;

	private static InterpreterOperation[] Number( IEnumerable<InterpreterOperation> operations )
	{
		InterpreterOperation[] numbered = operations.OrderBy( operation => operation.IsWide ).ToArray();
		for ( int i = 0; i < numbered.Length; i++ )
			numbered[i].Code = i;
		return numbered;
	}

	private static ScalarGroup Parse( string text )
		=> new( (ScalarKind)Kinds.IndexOf( text[0] ), text.Length > 1 ? text[1] - '0' : 1 );

	public static InterpreterOperation Find( string name, ScalarKind kind )
	{
		InterpreterOperation other = null;
		foreach ( InterpreterOperation operation in _byName[name] )
		{
			if ( operation.Arguments.Length == 0 || operation.Arguments[0].Kind == kind )
				return operation;
			if ( other is null || operation.Arguments[0].Kind == ScalarKind.Uint )
				other = operation;
		}

		return other ?? throw new NotSupportedException( name );
	}

	private static InterpreterOperation[] DescribeFlow() =>
	[
		new( End, "", "return" ),
		new( Jump, "u", "next = r[0] + {0}" ),
		new( JumpIfZero, "u u", "if ( {0} == 0u ) next = r[0] + {1}" ),
		new( JumpIfSet, "u u", "if ( {0} != 0u ) next = r[0] + {1}" ),
		new( Import, "u>u4", "imports[{0}]" ),
		new( LoadLocal, "u u>u", "r[GetPlace( {0}, {1} )]" ),
		new( StoreLocal, "u u u", "r[GetPlace( {0}, {1} )] = {2}" ),
		new( Export, "u u4", "exports[{0}] = {1}" ),
		new( StoreHeap, "u u", "Heap[{0}] = {1}" ) { Stage = ShaderStage.Compute },
		new( Discard, "", "discard" ) { Stage = ShaderStage.Fragment },
		new( Color, "u u u u u", "WriteColor( {0}, asfloat( uint4( {1}, {2}, {3}, {4} ) ) )" ) { Stage = ShaderStage.Fragment },
	];

	private static InterpreterOperation[] DescribeArithmetic() =>
	[
		new( Move, "u>u", "{0}" ),
		new( Select, "b u u>u", "{0} ? {1} : {2}" ),
		new( "+", "u u>u", "{0} + {1}" ),
		new( "+", "f f>f", "{0} + {1}" ),
		new( "-", "u u>u", "{0} - {1}" ),
		new( "-", "f f>f", "{0} - {1}" ),
		new( "*", "u u>u", "{0} * {1}" ),
		new( "*", "f f>f", "{0} * {1}" ),
		new( "&", "u u>u", "{0} & {1}" ),
		new( "|", "u u>u", "{0} | {1}" ),
		new( "^", "u u>u", "{0} ^ {1}" ),
		new( "<<", "u u>u", "{0} << {1}" ),
		new( ">>", "u u>u", "{0} >> {1}" ),
		new( ">>", "i u>i", "{0} >> {1}" ),
		new( "==", "u u>b", "{0} == {1}" ),
		new( "==", "f f>b", "{0} == {1}" ),
		new( "!=", "u u>b", "{0} != {1}" ),
		new( "!=", "f f>b", "{0} != {1}" ),
		new( "<", "u u>b", "{0} < {1}" ),
		new( "<", "i i>b", "{0} < {1}" ),
		new( "<", "f f>b", "{0} < {1}" ),
		new( "<=", "u u>b", "{0} <= {1}" ),
		new( "<=", "i i>b", "{0} <= {1}" ),
		new( "<=", "f f>b", "{0} <= {1}" ),
		new( "min", "u u>u" ),
		new( "min", "f f>f" ),
		new( "max", "f f>f" ),
		new( "clamp", "f f f>f" ),
		new( "float", "u>f" ),
		new( "float", "i>f" ),
		new( "uint", "f>u" ),
		new( "int", "f>i" ),
	];

	private static InterpreterOperation[] DescribeFunctions() =>
	[
		new( "ExactAdd", "f f>f" ),
		new( "ExactMultiply", "f f>f" ),
		new( "ExactMultiplyAdd", "f f f>f" ),
		new( "ExactDivide", "f f f>f" ),
		new( "rcp", "f>f" ),
		new( "abs", "i>i" ),
		new( "saturate", "f>f" ),
		new( "floor", "f>f" ),
		new( "ceil", "f>f" ),
		new( "trunc", "f>f" ),
		new( "RoundEven", "f>f" ),
		new( "sqrt", "f>f" ),
		new( "rsqrt", "f>f" ),
		new( "exp2", "f>f" ),
		new( "log2", "f>f" ),
		new( "sin", "f>f" ),
		new( "cos", "f>f" ),
		new( "isnan", "f>b" ),
		new( "ToSigned", "f>i" ),
		new( "ToUnsigned", "f>u" ),
		new( "f16tof32", "u>f" ),
		new( "f32tof16", "f>u" ),
		new( "PackHalves", "f2>u" ),
		new( "Extract", "u u u>u" ),
		new( "ExtractSigned", "u u u>u" ),
		new( "ReadBytes", "u>u" ),
		new( "ReadUniform", "u u>u" ),
		new( "ReadStorage", "u2 u>u" ),
		new( "AddOffset", "u2 i>u2" ),
		new( "IsWithin", "u2 u2 u>b" ),
		new( "SelectSample", "i2 u u>i2" ),
		new( "Swizzle", "f4 u>f4" ),
		new( "Insert", "u u u u>u" ),
		new( "MultiplyHigh", "u u b b>u" ),
		new( "FunnelLeft", "u u u b b b>u" ),
		new( "FunnelRight", "u u u b b b>u" ),
		new( "SmallFloat", "u u>u" ),
		new( "countbits", "u>u" ),
		new( "reversebits", "u>u" ),
		new( "firstbitlow", "u>u" ),
		new( "firstbithigh", "u>u" ),
		new( "firstbithigh", "i>u" ),
		new( "IsHelperLane", ">b" ) { Stage = ShaderStage.Fragment },
		new( "WaveGetLaneIndex", ">u" ) { Stage = ShaderStage.Fragment },
		new( "WaveReadLaneAt", "u u>u" ) { Stage = ShaderStage.Fragment },
		new( "WaveActiveBallot", "b>u4" ) { Stage = ShaderStage.Fragment },
	];

	private static IEnumerable<InterpreterOperation> DescribeTextures() =>
	[
		.. DescribeTexture( "Plane", "f2", "f2" ),
		.. DescribeTexture( "Planes", "f3", "f2" ),
		.. DescribeTexture( "Volume", "f3", "f3" ),
		.. DescribeTexture( "Cube", "f3", "f3" ),
	];

	private static IEnumerable<InterpreterOperation> DescribeTexture( string shape, string position, string place )
	{
		yield return new( $"Sample{shape}", $"u3 {position}>f4" ) { Stage = ShaderStage.Fragment };
		yield return new( $"SampleBias{shape}", $"u3 {position} f>f4" ) { Stage = ShaderStage.Fragment };
		yield return new( $"SampleLevel{shape}", $"u3 {position} f>f4" );
		yield return new( $"SampleGradient{shape}", $"u3 {position} {place} {place}>f4" );
		yield return new( $"MeasureLevel{shape}", $"u3 {place}>u2" ) { Stage = ShaderStage.Fragment };
		yield return new( $"MeasureSize{shape}", "u3 u>u4" );
		if ( shape != "Volume" )
		{
			yield return new( $"Compare{shape}", $"u3 {position} f>f4" );
			yield return new( $"Gather{shape}", $"u3 {position} u>f4" );
			yield return new( $"GatherDepth{shape}", $"u3 {position} f>f4" );
		}

		if ( shape == "Cube" )
			yield break;

		yield return new( $"Fetch{shape}", $"u3 {position.Replace( 'f', 'i' )} i>f4" );
		yield return new( $"Shift{shape}", $"u3 {place} {place.Replace( 'f', 'i' )} f>{place}" );
	}
}
