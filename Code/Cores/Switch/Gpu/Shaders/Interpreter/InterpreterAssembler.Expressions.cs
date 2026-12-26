namespace Emulotl.Switch;

public sealed partial class InterpreterAssembler
{
	private const string Input = "input";
	private const string Heap = "Heap";
	private const uint LargestOffset = ushort.MaxValue;

	private static readonly Dictionary<string, int> _precedence = new()
	{
		["||"] = 0,
		["&&"] = 1,
		["|"] = 2,
		["^"] = 3,
		["&"] = 4,
		["=="] = 5,
		["!="] = 5,
		["<"] = 6,
		["<="] = 6,
		[">"] = 6,
		[">="] = 6,
		["<<"] = 7,
		[">>"] = 7,
		["+"] = 8,
		["-"] = 8,
		["*"] = 9,
	};

	private Value ReadExpression()
	{
		Value condition = ReadBinary( 0 );
		if ( !_tokens.TryTake( "?" ) )
			return condition;

		Value first = ReadExpression();
		_tokens.Expect( ":" );
		Value second = ReadExpression();
		return Choose( condition, first, second );
	}

	private Value Choose( in Value condition, in Value first, in Value second )
	{
		ScalarKind kind = GetSharedKind( [first, second] );
		Value selected = Call( InterpreterOperation.Select, condition, Reinterpret( Convert( first, kind ), ScalarKind.Uint ), Reinterpret( Convert( second, kind ), ScalarKind.Uint ) );
		return Reinterpret( selected, kind );
	}

	private Value ReadBinary( int lowest )
	{
		Value first = ReadUnary();
		while ( _precedence.TryGetValue( _tokens.Current, out int precedence ) && precedence >= lowest )
		{
			string operation = _tokens.Take();
			first = Combine( operation, first, ReadBinary( precedence + 1 ) );
		}

		return first;
	}

	private Value Combine( string operation, in Value first, in Value second )
	{
		switch ( operation )
		{
			case "&&" or "||":
				return Reinterpret( Call( operation[..1], Convert( first, ScalarKind.Bool ), Convert( second, ScalarKind.Bool ) ), ScalarKind.Bool );
			case ">" or ">=":
				return Call( operation.Replace( '>', '<' ), second, first );
			case "+" when first.Kind != ScalarKind.Float && second.Parts is [{ Place: OperandPlace.Constant, Word: 0 }]:
				return first;
			default:
				return Call( operation, first, second );
		}
	}

	private Value ReadUnary()
	{
		if ( _tokens.TryTake( "!" ) )
			return Reinterpret( Call( "^", Convert( ReadUnary(), ScalarKind.Bool ), new Value( ScalarKind.Uint, [Constant( 1 )] ) ), ScalarKind.Bool );
		if ( _tokens.TryTake( "~" ) )
			return Call( "^", ReadUnary(), new Value( ScalarKind.Uint, [Constant( uint.MaxValue )] ) );
		if ( !_tokens.TryTake( "-" ) )
			return ReadPostfix( ReadPrimary() );

		Value value = ReadUnary();
		if ( value.Kind == ScalarKind.Float )
			return value with { Parts = value.Parts.Select( part => part.Negate() ).ToArray() };
		if ( value.Parts[0].Place == OperandPlace.Constant )
			return value with { Parts = value.Parts.Select( part => part with { Word = 0u - part.Word } ).ToArray() };
		return Reinterpret( Call( "-", new Value( ScalarKind.Uint, [Constant( 0 )] ), value ), ScalarKind.Int );
	}

	private Value ReadPostfix( Value value )
	{
		while ( true )
		{
			if ( _tokens.TryTake( "." ) )
			{
				int[] places = ParsePlaces( _tokens.Take() );
				value = value.Parts.Length == 1 ? value with { Parts = places.Select( _ => value.Parts[0] ).ToArray() } : Pick( value, places );
			}
			else if ( _tokens.Current == "[" )
				value = PickPart( value, ReadIndex() );
			else
				return value;
		}
	}

	private Value PickPart( in Value value, in Value index )
	{
		if ( index.Parts[0].Place == OperandPlace.Constant )
			return Pick( value, [(int)index.Parts[0].Word] );

		Value picked = Pick( value, [0] );
		for ( int i = 1; i < value.Parts.Length; i++ )
			picked = Choose( Call( "==", index, new Value( index.Kind, [Constant( (uint)i )] ) ), Pick( value, [i] ), picked );
		return picked;
	}

	private Value ReadPrimary()
	{
		if ( _tokens.TryTake( "(" ) )
		{
			Value value = ReadExpression();
			_tokens.Expect( ")" );
			return value;
		}

		if ( _tokens.IsNumber )
		{
			(ScalarKind kind, uint bits) = _tokens.TakeNumber();
			return new Value( kind, [Constant( bits )] );
		}

		string name = _tokens.Take();
		switch ( name )
		{
			case "true" or "false":
				return new Value( ScalarKind.Bool, [Constant( name == "true" ? 1u : 0u )] );
			case Heap:
				_tokens.Expect( "[" );
				Value address = ReadExpression();
				_tokens.Expect( "]" );
				return new Value( ScalarKind.Uint, [ReadHeap( address )] );
			case Input:
				_tokens.Expect( "." );
				return GetVariable( $"{Input}.{_tokens.Take()}" );
		}

		if ( _tokens.Current == "(" )
			return ReadCall( name );
		return _variables.TryGetValue( name, out Variable variable ) && variable.IsArray ? LoadElement( variable ) : GetVariable( name );
	}

	private InterpreterOperand ReadHeap( in Value address )
	{
		InterpreterOperand start = address.Parts[0];
		uint offset = 0;
		while ( start.IsPlainRegister && _code.TryTakeLast( "+", start.Register, out InterpreterOperand[] inputs ) )
		{
			if ( inputs[1].Place != OperandPlace.Constant || offset + inputs[1].Word > LargestOffset )
			{
				_code.Add( InterpreterOperation.Find( "+", ScalarKind.Uint ), start.Register, inputs );
				break;
			}

			offset += inputs[1].Word;
			start = inputs[0];
		}

		if ( start.Place != OperandPlace.Register )
			start = Emit( _move, [start] ).Parts[0];
		return new InterpreterOperand( OperandPlace.Heap, start.Register, offset );
	}

	private Value ReadCall( string name )
	{
		List<Value> arguments = new();
		for ( _tokens.Expect( "(" ); !_tokens.TryTake( ")" ); _tokens.TryTake( "," ) )
			arguments.Add( ReadExpression() );

		if ( TryParseType( name, out ScalarGroup type ) )
			return arguments.Count == 1 && type.Size == 1 ? Convert( arguments[0], type.Kind ) : Build( type, arguments );

		switch ( name )
		{
			case "asfloat":
				return Reinterpret( arguments[0], ScalarKind.Float );
			case "asuint":
				return Reinterpret( arguments[0], ScalarKind.Uint );
			case "abs" when arguments[0].Kind == ScalarKind.Float:
				return arguments[0] with { Parts = arguments[0].Parts.Select( part => part.Clear() ).ToArray() };
			case "ReadWord":
				return new Value( ScalarKind.Uint, [ReadHeap( arguments[0] )] );
			case "UnpackHalves":
				Value shifted = Call( ">>", arguments[0], new Value( ScalarKind.Uint, [Constant( 16 )] ) );
				return Join( ScalarKind.Float, [Call( "f16tof32", arguments[0] ), Call( "f16tof32", shifted )] );
			default:
				return Call( name, [.. arguments] );
		}
	}

	private Value Build( ScalarGroup type, List<Value> arguments )
	{
		Value joined = Join( type.Kind, arguments );
		if ( joined.Parts.Length == 1 )
			return joined with { Parts = Enumerable.Repeat( joined.Parts[0], type.Size ).ToArray() };
		return joined.Parts.Length == type.Size ? joined : throw new NotSupportedException( "Vector size" );
	}

	private Value Join( ScalarKind kind, List<Value> values ) => new( kind, values.SelectMany( value => Convert( value, kind ).Parts ).ToArray() );

	private Value Call( string name, params Value[] arguments )
	{
		InterpreterOperation operation = InterpreterOperation.Find( name, name is "<<" or ">>" ? arguments[0].Kind : GetSharedKind( arguments ) );
		if ( operation.Arguments.Length != arguments.Length )
			throw new NotSupportedException( $"{name} with {arguments.Length} arguments" );

		int width = operation.IsScalar ? arguments.Select( argument => argument.Parts.Length ).DefaultIfEmpty( 1 ).Max() : 1;
		for ( int i = 0; i < arguments.Length; i++ )
			arguments[i] = Convert( arguments[i], operation.Arguments[i].Kind );
		if ( width == 1 )
			return Emit( operation, arguments.SelectMany( ( argument, i ) => Fit( argument, operation.Arguments[i].Size ) ).ToArray() );

		return new Value( operation.Result.GetValueOrDefault().Kind, Enumerable.Range( 0, width )
			.Select( i => Emit( operation, arguments.Select( argument => argument.Parts[argument.Parts.Length == 1 ? 0 : i] ).ToArray() ).Parts[0] )
			.ToArray() );
	}

	private static InterpreterOperand[] Fit( in Value value, int size )
	{
		if ( value.Parts.Length == size )
			return value.Parts;
		return value.Parts.Length == 1 ? Enumerable.Repeat( value.Parts[0], size ).ToArray() : throw new NotSupportedException( "Vector size" );
	}

	private Value Emit( InterpreterOperation operation, InterpreterOperand[] inputs )
	{
		if ( operation.Stage is { } stage && stage != _stage )
			throw new NotSupportedException( $"{operation.Name} in a {_stage} program" );

		if ( operation.Result is not { } result )
		{
			_code.Add( operation, -1, inputs );
			return default;
		}

		int target = _code.AddRegisters( operation.IsWide ? InterpreterOperation.WideResult : 1 );
		_code.Add( operation, target, inputs );
		return new Value( result.Kind, Enumerable.Range( target, result.Size ).Select( Register ).ToArray() );
	}

	private static ScalarKind GetSharedKind( ReadOnlySpan<Value> values )
	{
		ScalarKind kind = ScalarKind.Bool;
		foreach ( Value value in values )
			kind = value.Kind > kind ? value.Kind : kind;
		return kind;
	}

	private static Value Reinterpret( in Value value, ScalarKind kind ) => value with { Kind = kind };

	private Value Convert( in Value value, ScalarKind kind )
	{
		if ( value.Kind == kind )
			return value;
		if ( kind == ScalarKind.Bool )
			return Call( "!=", value, new Value( value.Kind, [Constant( 0 )] ) );
		if ( value.Kind != ScalarKind.Float && kind != ScalarKind.Float )
			return Reinterpret( value, kind );
		if ( kind != ScalarKind.Float )
			return Call( kind == ScalarKind.Int ? "int" : "uint", value );
		if ( value.Kind == ScalarKind.Int && value.Parts is [{ Place: OperandPlace.Constant }] )
			return Number( (int)value.Parts[0].Word );
		return Call( "float", value );
	}
}
