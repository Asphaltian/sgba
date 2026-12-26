using System.IO;
using System.Text;

namespace Emulotl.Switch;

public sealed partial class ShaderTranslator
{
	private const int RegisterCount = 255;

	private sealed class Scope
	{
		public string Name { get; init; }
		public ShaderBlock Target { get; init; }
		public bool IsLoopBody { get; init; }
		public bool IsUsed { get; set; }
	}

	private readonly TranslatedShader _shader;
	private readonly ShaderHeader _header;
	private readonly ShaderGraph _graph;
	private readonly StringBuilder _text = new();
	private readonly List<Scope> _scopes = new();
	private readonly bool[] _registers = new bool[RegisterCount];
	private ShaderInstruction _instruction;
	private int _names;
	private bool _hasPredicateChange;

	private ShaderTranslator( ShaderStage stage, ShaderHeader header, IShaderCode code )
	{
		_header = header;
		_shader = new TranslatedShader { Stage = stage, WritesDepth = stage == ShaderStage.Fragment && header.WritesDepth };
		_graph = new ShaderGraph( code );
	}

	public static TranslatedShader Translate( ShaderStage stage, ShaderHeader header, IShaderCode code )
	{
		try
		{
			return new ShaderTranslator( stage, header, code ).Translate();
		}
		catch ( InvalidDataException ex )
		{
			return new TranslatedShader { Stage = stage, Missing = { ex.Message } };
		}
	}

	private TranslatedShader Translate()
	{
		if ( _shader.Stage == ShaderStage.Geometry && !ReadStrip() )
			return _shader;

		EmitTree( _graph.Entry, null );
		_shader.Declarations = Declare();
		_shader.Body = Assemble();
		return _shader;
	}

	private string Declare()
	{
		StringBuilder text = new();
		for ( int i = 0; i < _registers.Length; i++ )
		{
			if ( _registers[i] )
				text.Append( $"uint r{i} = 0u;\n" );
		}

		for ( int i = 0; i < ShaderInstruction.TruePredicate; i++ )
			text.Append( $"bool p{i} = false;\n" );

		text.Append( "bool isZero = false;\nbool isNegative = false;\nbool hasCarry = false;\nbool hasOverflow = false;\n" );
		if ( _usesLocalMemory )
			text.Append( $"uint local[{Math.Max( _header.LocalMemorySize / 4, 1 )}];\n" );
		return text.ToString();
	}

	private void Line( string text ) => _text.Append( text ).Append( '\n' );

	private string NewName( string prefix ) => $"{prefix}{_names++}";

	private string Temporary( string type, string value )
	{
		string name = $"{LocalPrefix}{_names++}";
		Line( $"{type} {name} = {value};" );
		return name;
	}

	private void Miss( string reason ) => _shader.Missing.Add( reason );

	private Scope Open( ShaderBlock target, bool isLoopBody = false )
	{
		Scope scope = new() { Name = NewName( "scope" ), Target = target, IsLoopBody = isLoopBody };
		_scopes.Add( scope );
		return scope;
	}

	private void Close( Scope scope, int start )
	{
		_scopes.Remove( scope );
		if ( !scope.IsUsed )
			return;

		_text.Insert( start, $"{scope.Name}: do {{\n" );
		Line( "} while ( false );" );
	}

	private void EmitTree( ShaderBlock block, ShaderBlock next )
	{
		if ( block.IsLoopHeader )
		{
			List<ShaderBlock> followers = block.Children.Where( child => !child.IsInside( block.Loop ) ).ToList();
			EmitFollowers( block, followers, followers.Count, next );
			return;
		}

		EmitMerges( block, next );
	}

	private void EmitMerges( ShaderBlock block, ShaderBlock next )
	{
		List<ShaderBlock> merges = block.Children.Where( child => child.IsMerge && (!block.IsLoopHeader || child.IsInside( block.Loop )) ).ToList();
		EmitWithin( block, merges, merges.Count, next );
	}

	private void EmitFollowers( ShaderBlock header, List<ShaderBlock> followers, int count, ShaderBlock next )
	{
		if ( count <= 1 )
		{
			EmitLoop( header, count == 0 ? null : followers[0] );
			if ( count == 1 )
				EmitTree( followers[0], next );
			return;
		}

		ShaderBlock last = followers[count - 1];
		int start = _text.Length;
		Scope scope = Open( last );
		EmitFollowers( header, followers, count - 1, last );
		Close( scope, start );
		EmitTree( last, next );
	}

	private void EmitLoop( ShaderBlock header, ShaderBlock follower )
	{
		Scope loop = Open( follower );
		Line( $"{loop.Name}: for ( ;; ) {{" );

		int start = _text.Length;
		Scope body = Open( header, isLoopBody: true );
		EmitMerges( header, header );
		Close( body, start );

		_scopes.Remove( loop );
		Line( "}" );
	}

	private void EmitWithin( ShaderBlock block, List<ShaderBlock> merges, int count, ShaderBlock next )
	{
		if ( count == 0 )
		{
			EmitBlock( block, next );
			return;
		}

		ShaderBlock last = merges[count - 1];
		int start = _text.Length;
		Scope scope = Open( last );
		EmitWithin( block, merges, count - 1, last );
		Close( scope, start );
		EmitTree( last, next );
	}

	private void EmitBlock( ShaderBlock block, ShaderBlock next )
	{
		_block = block;
		if ( block == _graph.Exit )
		{
			EmitExit();
			return;
		}

		EmitInstructions( block );
		EndValues();
		if ( block.Branch is not ShaderInstruction branch )
		{
			EmitJump( block, block.Taken, next );
			return;
		}

		string condition = block.Selector is { } selector ? $"{Register( branch.Ra )} == {Number( selector )}" : Predicate( branch.Predicate, branch.IsPredicateInverted );
		if ( block.Selector is null && branch.Operation != ShaderOperation.Cal && branch.Field( 0, 5 ) != (int)ShaderCondition.Always )
			condition = $"({condition} && {Condition( (ShaderCondition)branch.Field( 0, 5 ) )})";

		Line( $"if ( {condition} ) {{" );
		EmitJump( block, block.Taken, next );
		Line( "} else {" );
		EmitJump( block, block.Next, next );
		Line( "}" );
	}

	private void EmitJump( ShaderBlock block, ShaderBlock target, ShaderBlock next )
	{
		if ( target == next )
			return;

		for ( int i = _scopes.Count - 1; i >= 0; i-- )
		{
			Scope scope = _scopes[i];
			if ( scope.Target != target )
				continue;

			bool isInnermost = i == _scopes.Count - 1;
			scope.IsUsed |= !scope.IsLoopBody || !isInnermost;
			Line( isInnermost ? scope.IsLoopBody ? "continue;" : "break;" : $"break {scope.Name};" );
			return;
		}

		EmitTree( target, next );
	}

	private void EmitInstructions( ShaderBlock block )
	{
		string open = null;
		foreach ( ShaderInstruction instruction in block.Instructions )
		{
			string condition = instruction.IsConditional ? Predicate( instruction.Predicate, instruction.IsPredicateInverted ) : null;
			if ( open is not null && (condition != open || _hasPredicateChange) )
			{
				CloseGroup();
				open = null;
			}

			if ( condition is not null && open is null )
				OpenGroup( condition );

			open = condition;
			_hasPredicateChange = false;
			_instruction = instruction;
			EmitInstruction();
		}

		if ( open is not null )
			CloseGroup();
	}

	private void EmitInstruction()
	{
		switch ( _instruction.Operation )
		{
			case ShaderOperation.Nop:
			case ShaderOperation.Depbar:
			case ShaderOperation.Votevtg:
				return;
			case ShaderOperation.Kil:
				EmitKill();
				return;
		}

		bool isKnown = EmitFloat() || EmitInteger() || EmitLogic() || EmitConversion() || EmitHalf() || EmitInterface()
			|| EmitMemory() || EmitTexture() || EmitImage() || EmitLane() || EmitVideo() || EmitGeometry();
		if ( !isKnown )
			Miss( _instruction.Operation == ShaderOperation.None ? $"0x{_instruction.Bits:X16}" : _instruction.Operation.ToString() );
	}

	private void EmitKill()
	{
		ShaderCondition condition = (ShaderCondition)_instruction.Field( 0, 5 );
		if ( _shader.Stage == ShaderStage.Fragment )
			Line( condition == ShaderCondition.Always ? "discard;" : $"if ( {Condition( condition )} ) discard;" );
	}
}
