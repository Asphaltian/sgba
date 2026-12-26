namespace Emulotl.Switch;

public sealed partial class InterpreterAssembler
{
	private const string OutputPrefix = "result.";

	private readonly record struct Value( ScalarKind Kind, InterpreterOperand[] Parts );

	private readonly record struct Variable( ScalarKind Kind, int First, int Size, bool IsArray = false );

	private readonly record struct Scope( string Name, InterpreterLabel Next, InterpreterLabel End );

	private readonly ShaderStage _stage;
	private readonly InterpreterTokens _tokens;
	private readonly InterpreterInterface _interface;
	private readonly InterpreterCode _code = new();
	private readonly Dictionary<string, Variable> _variables = new();
	private readonly Dictionary<int, Value> _inputs = new();
	private readonly List<string> _outputs = new();
	private readonly List<Scope> _scopes = new();

	private InterpreterAssembler( ShaderStage stage, string text, string entry, InterpreterInterface ports = null )
	{
		_stage = stage;
		int start = text.IndexOf( entry, StringComparison.Ordinal );
		_tokens = new InterpreterTokens( text, text.IndexOf( '{', start ) );
		_interface = ports;
	}

	public static uint[] AssembleVertex( string text, PipelineState state )
	{
		InterpreterInterface ports = new( state );
		return new InterpreterAssembler( ShaderStage.Vertex, text, "MainVs(", ports ).Read( ports.VertexInputs ).Assemble();
	}

	public static uint[] AssemblePixel( string text, PipelineState state )
	{
		InterpreterInterface ports = new( state );
		InterpreterCode code = new InterpreterAssembler( ShaderStage.Fragment, text, "MainPs(", ports ).Read( ports.PixelInputs );
		List<uint> words = [.. new uint[RecordLayout.OutputCount]];
		uint unwritten = 0;
		for ( int i = 0; i < RecordLayout.OutputCount; i++ )
		{
			bool isWritten = code.WritesColor( i );
			if ( !isWritten && unwritten != 0 )
			{
				words[i] = unwritten;
				continue;
			}

			words[i] = (uint)words.Count;
			words.AddRange( code.CopyForOutput( i ).Assemble() );
			if ( !isWritten )
				unwritten = words[i];
		}

		return [.. words];
	}

	public static uint[] AssembleCompute( string text ) => new InterpreterAssembler( ShaderStage.Compute, text, "MainCs(" ).Read( InterpreterInterface.ComputeInputs ).Assemble();

	private InterpreterCode Read( IEnumerable<InterpreterPort> inputs )
	{
		foreach ( InterpreterPort port in inputs )
			Import( port );
		ReadStatement();
		AddEnd();
		return _code;
	}

	private void AddEnd() => _code.Add( InterpreterOperation.Find( InterpreterOperation.End, default ), -1, [] );

	private void Import( in InterpreterPort port )
	{
		InterpreterOperand[] parts = port.Places.Select( LoadInput ).ToArray();
		if ( port.IsScreenLinear )
		{
			Value width = GetVariable( InterpreterInterface.PixelWidth );
			parts = Call( "*", new Value( ScalarKind.Float, parts ), Call( "rcp", width ) ).Parts;
		}

		Declare( port.Name, port.Kind, parts.Length );
		Assign( port.Name, Enumerable.Range( 0, parts.Length ).ToArray(), new Value( port.Kind, parts ) );
	}

	private InterpreterOperand LoadInput( int place )
	{
		if ( place == InterpreterInterface.Unused )
			return Constant( 0 );

		(int slot, int part) = Math.DivRem( place, InterpreterInterface.SlotSize );
		if ( !_inputs.TryGetValue( slot, out Value input ) )
			_inputs[slot] = input = Emit( InterpreterOperation.Find( InterpreterOperation.Import, ScalarKind.Uint ), [Constant( (uint)slot )] );
		return input.Parts[part];
	}

	private void Declare( string name, ScalarKind kind, int size ) => _variables[name] = new Variable( kind, _code.AddRegisters( size ), size );

	private Value GetVariable( string name )
	{
		if ( !_variables.TryGetValue( name, out Variable variable ) )
			throw new NotSupportedException( name );
		return new Value( variable.Kind, Enumerable.Range( variable.First, variable.Size ).Select( Register ).ToArray() );
	}

	private static InterpreterOperand Register( int register ) => new( OperandPlace.Register, register, 0 );

	private static InterpreterOperand Constant( uint word ) => new( OperandPlace.Constant, 0, word );

	private static Value Number( float value ) => new( ScalarKind.Float, [Constant( BitConverter.SingleToUInt32Bits( value ) )] );

	private void Assign( string name, int[] places, Value value )
	{
		Variable variable = _variables[name];
		value = Convert( value, variable.Kind );
		for ( int i = 0; i < places.Length; i++ )
			_code.Add( _move, variable.First + places[i], [value.Parts[value.Parts.Length == 1 ? 0 : i]] );
	}

	private static readonly InterpreterOperation _move = InterpreterOperation.Find( InterpreterOperation.Move, ScalarKind.Uint );

	private void ReadStatement()
	{
		string label = null;
		if ( _tokens.IsName && _tokens.Following == ":" )
		{
			label = _tokens.Take();
			_tokens.Take();
		}

		switch ( _tokens.Current )
		{
			case "{":
				ReadBlock();
				return;
			case "if":
				ReadCondition();
				return;
			case "do":
				ReadScope( label );
				return;
			case "for":
				ReadLoop( label );
				return;
			case "break" or "continue":
				ReadExit();
				return;
			case "return":
				ReadReturn();
				return;
			case InterpreterOperation.Discard:
				_tokens.Take();
				_code.Add( InterpreterOperation.Find( InterpreterOperation.Discard, default ), -1, [] );
				_tokens.Expect( ";" );
				return;
			case InterpreterOperation.Color:
				ReadCall( _tokens.Take() );
				return;
			default:
				ReadAssignment();
				_tokens.Expect( ";" );
				return;
		}
	}

	private void ReadBlock()
	{
		_tokens.Expect( "{" );
		while ( !_tokens.TryTake( "}" ) )
			ReadStatement();
	}

	private void ReadCondition()
	{
		_tokens.Expect( "if" );
		_tokens.Expect( "(" );
		InterpreterOperand condition = Convert( ReadExpression(), ScalarKind.Bool ).Parts[0];
		_tokens.Expect( ")" );

		bool isInverted = condition.IsPlainRegister && TryTakeInversion( ref condition );
		InterpreterLabel other = new();
		if ( _tokens.Current == "{" && _tokens.Following == "}" )
		{
			ReadBlock();
			if ( !_tokens.TryTake( "else" ) )
				return;

			AddJump( condition, !isInverted, other );
			ReadStatement();
			_code.Mark( other );
			return;
		}

		AddJump( condition, isInverted, other );
		ReadStatement();
		if ( _tokens.TryTake( "else" ) )
		{
			InterpreterLabel end = new();
			AddJump( end );
			_code.Mark( other );
			ReadStatement();
			_code.Mark( end );
			return;
		}

		_code.Mark( other );
	}

	private bool TryTakeInversion( ref InterpreterOperand condition )
	{
		if ( !_code.TryTakeLast( "^", condition.Register, out InterpreterOperand[] inputs ) )
			return false;

		if ( inputs[1] == Constant( 1 ) )
		{
			condition = inputs[0];
			return true;
		}

		_code.Add( InterpreterOperation.Find( "^", ScalarKind.Uint ), condition.Register, inputs );
		return false;
	}

	private void AddJump( InterpreterLabel label )
		=> _code.Add( InterpreterOperation.Find( InterpreterOperation.Jump, ScalarKind.Uint ), -1, [], label );

	private void AddJump( in InterpreterOperand condition, bool isWhenSet, InterpreterLabel label )
		=> _code.Add( InterpreterOperation.Find( isWhenSet ? InterpreterOperation.JumpIfSet : InterpreterOperation.JumpIfZero, ScalarKind.Uint ), -1, [condition], label );

	private void ReadScope( string name )
	{
		_tokens.Expect( "do" );
		InterpreterLabel end = new();
		Scope scope = new( name, end, end );
		_scopes.Add( scope );
		ReadStatement();
		_scopes.Remove( scope );
		foreach ( string token in (string[])["while", "(", "false", ")", ";"] )
			_tokens.Expect( token );
		_code.Mark( scope.End );
	}

	private void ReadLoop( string name )
	{
		foreach ( string token in (string[])["for", "(", ";", ";", ")"] )
			_tokens.Expect( token );

		Scope scope = new( name, new InterpreterLabel(), new InterpreterLabel() );
		_code.Mark( scope.Next );
		_scopes.Add( scope );
		ReadStatement();
		_scopes.Remove( scope );
		AddJump( scope.Next );
		_code.AddLoop( scope.Next.Position );
		_code.Mark( scope.End );
	}

	private void ReadExit()
	{
		bool isBreak = _tokens.Take() == "break";
		string name = _tokens.IsName ? _tokens.Take() : null;
		_tokens.Expect( ";" );
		Scope scope = name is null ? _scopes[^1] : _scopes.Find( scope => scope.Name == name );
		AddJump( isBreak ? scope.End : scope.Next );
	}

	private void ReadReturn()
	{
		_tokens.Take();
		_tokens.Take();
		_tokens.Expect( ";" );
		Export();
		AddEnd();
	}

	private void Export()
	{
		Dictionary<int, InterpreterOperand> exports = new();
		foreach ( string name in _outputs )
		{
			if ( !_interface.TryGetOutput( name, out InterpreterPort port ) )
				continue;

			Value value = GetVariable( name );
			if ( port.IsScreenLinear )
				value = Call( "*", value, GetVariable( InterpreterInterface.VertexWidth ) );
			for ( int i = 0; i < port.Places.Length; i++ )
				exports[port.Places[i]] = value.Parts[i];
		}

		foreach ( int slot in exports.Keys.Where( place => place != InterpreterInterface.Unused ).Select( place => place / InterpreterInterface.SlotSize ).Distinct() )
		{
			IEnumerable<InterpreterOperand> parts = Enumerable.Range( slot * InterpreterInterface.SlotSize, InterpreterInterface.SlotSize )
				.Select( place => exports.GetValueOrDefault( place, Constant( 0 ) ) );
			_code.Add( InterpreterOperation.Find( InterpreterOperation.Export, ScalarKind.Uint ), -1, [Constant( (uint)slot ), .. parts] );
		}
	}

	private void ReadAssignment()
	{
		string name = _tokens.Take();
		if ( TryParseType( name, out ScalarGroup type ) )
		{
			name = _tokens.Take();
			ReadDeclaration( name, type );
			return;
		}

		if ( name == Heap )
		{
			StoreWord();
			return;
		}

		if ( name is "Output" or "Varyings" )
		{
			_tokens.Take();
			return;
		}

		bool isOutput = name + "." == OutputPrefix;
		if ( isOutput )
		{
			_tokens.Expect( "." );
			name = OutputPrefix + _tokens.Take();
		}

		int[] places = null;
		if ( _variables.TryGetValue( name, out Variable variable ) && variable.IsArray )
		{
			StoreElement( variable );
			return;
		}

		if ( _tokens.TryTake( "." ) )
			places = ParsePlaces( _tokens.Take() );

		string assignment = _tokens.Take();
		Value value = ReadExpression();
		if ( isOutput && !_variables.ContainsKey( name ) )
		{
			Declare( name, value.Kind, value.Parts.Length );
			_outputs.Add( name );
		}

		places ??= Enumerable.Range( 0, GetVariable( name ).Parts.Length ).ToArray();
		if ( assignment != "=" )
			value = Call( assignment[..^1], Pick( GetVariable( name ), places ), value );
		Assign( name, places, value );
	}

	private void ReadDeclaration( string name, ScalarGroup type )
	{
		if ( _tokens.Current == "[" )
		{
			int size = (int)TakeConstant( ReadIndex() );
			_variables[name] = new Variable( type.Kind, _code.AddRegisters( size ), size, IsArray: true );
			Assign( name, [0], Number( 0f ) );
			return;
		}

		if ( !_tokens.TryTake( "=" ) )
		{
			Declare( name, type.Kind, type.Size );
			return;
		}

		Value value = ReadExpression();
		Declare( name, type.Kind, type.Size );
		Assign( name, Enumerable.Range( 0, type.Size ).ToArray(), value );
	}

	private Value ReadIndex()
	{
		_tokens.Expect( "[" );
		Value index = ReadExpression();
		_tokens.Expect( "]" );
		return index;
	}

	private void StoreWord()
	{
		Value address = ReadIndex();
		_tokens.Expect( "=" );
		Value value = Convert( ReadExpression(), ScalarKind.Uint );
		_code.Add( InterpreterOperation.Find( InterpreterOperation.StoreHeap, ScalarKind.Uint ), -1, [address.Parts[0], value.Parts[0]] );
	}

	private void StoreElement( in Variable array )
	{
		Value index = ReadIndex();
		_tokens.Expect( "=" );
		Value value = Convert( ReadExpression(), array.Kind );
		_code.Add( InterpreterOperation.Find( InterpreterOperation.StoreLocal, ScalarKind.Uint ), -1, [GetAddress( array ), index.Parts[0], value.Parts[0]] );
	}

	private Value LoadElement( in Variable array )
		=> Reinterpret( Emit( InterpreterOperation.Find( InterpreterOperation.LoadLocal, ScalarKind.Uint ), [GetAddress( array ), ReadIndex().Parts[0]] ), array.Kind );

	private static InterpreterOperand GetAddress( in Variable array ) => new( OperandPlace.Address, array.First, 0 );

	private static int[] ParsePlaces( string text )
	{
		const string Components = "xyzw";

		int[] places = text.Select( letter => Components.IndexOf( letter ) ).ToArray();
		return places.Contains( -1 ) ? throw new NotSupportedException( text ) : places;
	}

	private static uint TakeConstant( in Value value )
		=> value.Parts[0].Place == OperandPlace.Constant ? value.Parts[0].Word : throw new NotSupportedException( "Indexed by a register" );

	private static Value Pick( Value value, int[] places ) => value with { Parts = places.Select( place => value.Parts[place] ).ToArray() };

	private static bool TryParseType( string text, out ScalarGroup type )
	{
		int size = text[^1] is >= '2' and <= '4' ? text[^1] - '0' : 1;
		ReadOnlySpan<char> name = size > 1 ? text.AsSpan( 0, text.Length - 1 ) : text;
		ScalarKind? kind = name switch
		{
			"uint" => ScalarKind.Uint,
			"int" => ScalarKind.Int,
			"float" => ScalarKind.Float,
			"bool" => ScalarKind.Bool,
			_ => null,
		};
		type = new ScalarGroup( kind.GetValueOrDefault(), size );
		return kind is not null;
	}
}
