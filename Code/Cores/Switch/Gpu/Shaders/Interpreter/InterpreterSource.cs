using System.Globalization;
using System.Text;

namespace Emulotl.Switch;

public static class InterpreterSource
{
	private const int StepLimit = 1 << 14;
	private const int ThreadCount = 64;
	private const string Names = "abcdefgh";

	private static readonly string _varyings = $$"""
		struct Varyings
		{
			float w : TEXCOORD0;
			nointerpolation uint record : TEXCOORD1;
			nointerpolation uint4 flat : TEXCOORD2;
			float4 smooth[{{InterpreterInterface.SmoothCount}}] : TEXCOORD3;
			float4 position : SV_Position;
		};


		""";

	public static ShaderProgram Build() => new( BuildVertex(), BuildPixel() ) { IsInterpreter = true };

	private static string BuildVertex()
	{
		StringBuilder text = new( _varyings );
		AppendMachine( text, ShaderStage.Vertex );
		text.Append( CultureInfo.InvariantCulture, $$"""
			[shader( "vertex" )]
			Varyings MainVs( uint index : SV_VertexID, uint instance : SV_InstanceID, uint argument : SV_StartInstanceLocation )
			{
				imports[0] = uint4( index, instance, argument, 0u );
				uint record = argument & {{RecordLayout.PlaceMask}}u;
				Run( Heap[record + {{RecordLayout.VertexCode}}] );
				Varyings result;
				result.position = asfloat( exports[0] );
				result.w = result.position.w;
				uint bias = Heap[record + {{RecordLayout.DepthBias}}];
				if ( bias != 0u ) result.position.z = asfloat( asuint( result.position.z / result.w ) + bias ) * result.w;
				result.record = argument;
				result.flat = exports[{{InterpreterInterface.FirstFlat}}];
				[ForceUnroll]
				for ( int i = 0; i < {{InterpreterInterface.SmoothCount}}; i++ )
					result.smooth[i] = asfloat( exports[i + {{InterpreterInterface.FirstSmooth}}] );
				return result;
			}

			""" );
		return text.ToString();
	}

	private static string BuildPixel()
	{
		StringBuilder text = new( _varyings );
		text.Append( CultureInfo.InvariantCulture, $$"""
			struct Output
			{
				float4 color : SV_Target0;
			};

			static uint record;
			static uint options;
			static uint target;
			static float4 color;

			void WriteColor( uint index, float4 value )
			{
				if ( index == 0u && FailsAlphaTest( options >> {{RecordLayout.AlphaTestShift}} & 7u, value.w, asfloat( Heap[record + {{RecordLayout.AlphaReference}}] ) ) ) discard;
				if ( index == target ) color = LimitColor( value, options >> index * {{RecordLayout.RangeBits}}u & 3u );
			}


			""" );
		AppendMachine( text, ShaderStage.Fragment );
		text.Append( CultureInfo.InvariantCulture, $$"""
			[shader( "pixel" )]
			Output MainPs( Varyings input, bool isHostFront : SV_IsFrontFace )
			{
				record = input.record & {{RecordLayout.PlaceMask}}u;
				target = input.record >> {{RecordLayout.OutputShift}};
				options = Heap[record + {{RecordLayout.Options}}];
				if ( (options >> {{RecordLayout.CullShift}} & 3u) == (isHostFront ? {{(int)CullMode.Front}}u : {{(int)CullMode.Back}}u) ) discard;
				color = 0.0;
				imports[0] = uint4( input.record, asuint( input.w ), uint( isHostFront ), 0u );
				imports[1] = asuint( input.position );
				uint outputs = Heap[record + {{RecordLayout.PixelCode}}];
				uint code = outputs + Heap[outputs + target];
				uint used = Heap[code + {{InterpreterCode.UsedInputs}}];
				imports[{{InterpreterInterface.FirstFlat}}] = input.flat;
				[ForceUnroll]
				for ( uint i = 0u; i < {{InterpreterInterface.SmoothCount}}u; i++ )
					if ( (used >> i + {{InterpreterInterface.FirstSmooth}}u & 1u) != 0u ) imports[i + {{InterpreterInterface.FirstSmooth}}u] = asuint( input.smooth[i] );
				Run( code );
				Output result;
				result.color = color;
				return result;
			}

			""" );
		return text.ToString();
	}

	public static ShaderProgram BuildCompute()
	{
		StringBuilder text = new();
		AppendMachine( text, ShaderStage.Compute );
		text.Append( CultureInfo.InvariantCulture, $$"""
			int2 uRecord < Attribute( "uRecord" ); >;
			int2 uCode < Attribute( "uCode" ); >;
			int3 uSize < Attribute( "uSize" ); >;
			int3 uThreads < Attribute( "uThreads" ); >;

			[numthreads( {{ThreadCount}}, 1, 1 )]
			[shader( "compute" )]
			void MainCs( uint3 thread : SV_DispatchThreadID )
			{
				uint3 size = uint3( uSize );
				uint3 threads = uint3( uThreads );
				uint row = thread.x / threads.x;
				uint3 place = uint3( thread.x % threads.x, row % threads.y, row / threads.y );
				if ( place.z >= threads.z ) return;
				imports[0] = uint4( place % size, uint( uRecord.x ) );
				imports[1] = uint4( place / size, uint( uRecord.y ) );
				Run( {{HeapPlace.Join( "uCode" )}} );
			}

			""" );
		return new ShaderProgram( text.ToString() ) { IsInterpreter = true };
	}

	private static void AppendMachine( StringBuilder text, ShaderStage stage )
	{
		ILookup<bool, InterpreterOperation> operations = InterpreterOperation.All
			.Where( operation => operation.Stage is null || operation.Stage == stage )
			.ToLookup( operation => operation.IsWide );
		text.Append( CultureInfo.InvariantCulture, $$"""
			static uint r[{{InterpreterCode.RegisterCount}}];
			static uint4 imports[{{InterpreterInterface.SlotCount}}];
			static uint4 exports[{{InterpreterInterface.SlotCount}}];

			uint Read( uint operand )
			{
				uint place = operand & 0xFFFFu;
				uint value = (operand & {{InterpreterCode.FromHeap}}u) != 0u ? ReadWord( r[operand >> {{InterpreterCode.BaseShift}} & 0xFFu] + place ) : r[place];
				if ( (operand & {{InterpreterCode.Absolute}}u) != 0u ) value &= {{~InterpreterCode.Negated}}u;
				return value ^ (operand & {{InterpreterCode.Negated}}u);
			}

			uint GetPlace( uint start, uint index )
			{
				return min( start + index, {{InterpreterCode.RegisterCount - 1}}u );
			}

			void Run( uint block )
			{
				r[{{InterpreterCode.BlockRegister}}] = block;
				uint next = block + Heap[block];
				for ( uint step = 0u; step < {{StepLimit}}u; step++ )
				{
					uint at = next;
					uint word = Heap[at];
					uint operation = word & 0xFFu;
					uint place = word >> {{InterpreterCode.TargetShift}} & 0xFFu;
					uint length = word >> {{InterpreterCode.LengthShift}};
					{{DescribeReads( 0, InterpreterOperation.SimpleOperands )}}
					next = at + length;
					if ( operation < {{InterpreterOperation.WideStart}}u )
					{
						uint value = 0u;
						switch ( operation )
						{
							{{DescribeCases( operations[false] )}}
						}
						r[place] = value;
					}
					else
					{
						{{DescribeReads( InterpreterOperation.SimpleOperands, InterpreterOperation.WideOperands )}}
						uint4 value = 0u;
						switch ( operation )
						{
							{{DescribeCases( operations[true] )}}
						}
						r[place] = value.x;
						r[place + 1u] = value.y;
						r[place + 2u] = value.z;
						r[place + 3u] = value.w;
					}
				}
			}


			""" );
	}

	private static string DescribeReads( int start, int end )
		=> string.Join( ' ', Enumerable.Range( start, end - start ).Select( i => $"uint {Names[i]} = Read( Heap[at + {i + 1}u] );" ) );

	private static string DescribeCases( IEnumerable<InterpreterOperation> operations )
		=> string.Join( "\n\t\t\t\t", operations.Select( operation => $"case {operation.Code}u: {Describe( operation )}; break;" ) );

	private static string Describe( InterpreterOperation operation )
	{
		int read = 0;
		object[] arguments = new object[operation.Arguments.Length];
		for ( int i = 0; i < arguments.Length; i++ )
			arguments[i] = Describe( operation.Arguments[i], ref read );
		string text = string.Format( CultureInfo.InvariantCulture, operation.Text, arguments );
		if ( operation.Result is not { } result )
			return text;

		string bits = result.Kind == ScalarKind.Float ? $"asuint( {text} )" : result.Size > 1 ? $"uint{result.Size}( {text} )" : $"uint( {text} )";
		return operation.IsWide ? $"value.{"xyzw"[..result.Size]} = {bits}" : $"value = {bits}";
	}

	private static string Describe( ScalarGroup argument, ref int read )
	{
		string[] words = new string[argument.Size];
		for ( int i = 0; i < words.Length; i++ )
			words[i] = Describe( argument.Kind, DescribeRead( read++ ) );
		return argument.Size == 1 ? words[0] : $"{argument.Kind.ToString().ToLowerInvariant()}{argument.Size}( {string.Join( ", ", words )} )";
	}

	private static string DescribeRead( int index ) => index < Names.Length ? $"{Names[index]}" : $"Read( Heap[at + {index + 1}u] )";

	private static string Describe( ScalarKind kind, string name ) => kind switch
	{
		ScalarKind.Bool => $"({name} != 0u)",
		ScalarKind.Int => $"int( {name} )",
		ScalarKind.Float => $"asfloat( {name} )",
		_ => name,
	};
}
