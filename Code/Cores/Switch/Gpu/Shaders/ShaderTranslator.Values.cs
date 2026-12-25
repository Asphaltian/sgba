using System.Text;

namespace Emulotl.Switch;

public sealed partial class ShaderTranslator
{
	private const char LocalPrefix = 'x';
	private const char StoreMark = '\u0001';
	private const string UnsignedCast = "asuint(";

	private readonly record struct RegisterValue( string Text, bool IsFloat );

	private sealed class RegisterStore
	{
		public ShaderBlock Block { get; init; }
		public int Register { get; init; }
		public string Text { get; init; }
		public bool IsRead { get; set; }
		public bool IsLast { get; set; }
	}

	private readonly RegisterValue?[] _values = new RegisterValue?[RegisterCount];
	private readonly RegisterValue?[] _outerValues = new RegisterValue?[RegisterCount];
	private readonly List<RegisterStore>[] _reaching = new List<RegisterStore>[RegisterCount];
	private readonly List<RegisterStore> _stores = new();
	private readonly List<int> _groupWrites = new();
	private int _groupStart = -1;

	private string Register( int index )
	{
		if ( index >= ShaderInstruction.ZeroRegister )
			return "0u";
		if ( _values[index] is { } value )
			return AsUnsigned( value );

		_registers[index] = true;
		if ( !_block.Defined.Has( index ) )
			_block.Used.Add( index );
		_reaching[index]?.ForEach( store => store.IsRead = true );
		return $"r{index}";
	}

	private static string AsUnsigned( RegisterValue value ) => value.IsFloat ? $"{UnsignedCast}{value.Text})" : value.Text;

	private static bool IsLocal( ReadOnlySpan<char> text ) => text.Length > 1 && text[0] == LocalPrefix && !text[1..].ContainsAnyExceptInRange( '0', '9' );

	private static bool IsFloatLocal( string text )
		=> text.StartsWith( UnsignedCast, StringComparison.Ordinal ) && IsLocal( text.AsSpan( UnsignedCast.Length, text.Length - UnsignedCast.Length - 1 ) );

	private static string RemoveCast( string text ) => text[UnsignedCast.Length..^1];

	private void Write( int register, string value ) => Assign( register, value, isFloat: false );

	private void Assign( int register, string value, bool isFloat )
	{
		if ( register >= ShaderInstruction.ZeroRegister )
			return;

		if ( !isFloat && IsFloatLocal( value ) )
		{
			value = RemoveCast( value );
			isFloat = true;
		}

		if ( !IsLocal( value ) )
			value = Temporary( isFloat ? "float" : "uint", value );

		if ( _groupStart < 0 )
		{
			_block.Defined.Add( register );
			_reaching[register]?.Clear();
		}
		else if ( !_groupWrites.Contains( register ) )
		{
			_outerValues[register] = _values[register];
			_groupWrites.Add( register );
		}

		_values[register] = new RegisterValue( value, isFloat );
	}

	private void OpenGroup( string condition )
	{
		_groupStart = _text.Length;
		Line( $"if ( {condition} ) {{" );
	}

	private void CloseGroup()
	{
		foreach ( int register in _groupWrites )
		{
			if ( _outerValues[register] is { } outer )
				_text.Insert( _groupStart, Store( register, outer ) );
			_text.Append( Store( register, _values[register].Value ) );
			_values[register] = null;
		}

		_groupWrites.Clear();
		_groupStart = -1;
		Line( "}" );
	}

	private string Store( int register, RegisterValue value )
	{
		RegisterStore store = new() { Block = _block, Register = register, Text = $"r{register} = {AsUnsigned( value )};\n" };
		(_reaching[register] ??= new()).Add( store );
		_stores.Add( store );
		return $"{StoreMark}{_stores.Count - 1}\n";
	}

	private void EndValues()
	{
		for ( int i = 0; i < RegisterCount; i++ )
		{
			if ( _values[i] is { } value )
				_text.Append( Store( i, value ) );
			_values[i] = null;

			_reaching[i]?.ForEach( store => store.IsLast = true );
			_reaching[i]?.Clear();
		}
	}

	private string Assemble()
	{
		_graph.FindLiveRegisters();
		StringBuilder body = new( _text.Length );
		foreach ( string line in _text.ToString().Split( '\n', StringSplitOptions.RemoveEmptyEntries ) )
		{
			if ( line[0] != StoreMark )
			{
				body.Append( line ).Append( '\n' );
				continue;
			}

			RegisterStore store = _stores[int.Parse( line.AsSpan( 1 ) )];
			if ( store.IsRead || store.IsLast && store.Block.LiveAfter.Has( store.Register ) )
				body.Append( store.Text );
		}

		return body.ToString();
	}
}
