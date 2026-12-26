namespace Emulotl.Switch;

public sealed partial class ShaderTranslator
{
	private const int WordAccess = 4;

	private readonly record struct GlobalWord( string Storage, string Offset );

	private bool _usesLocalMemory;

	private bool EmitMemory()
	{
		switch ( _instruction.Operation )
		{
			case ShaderOperation.Ldl:
				EmitLoad( "local" );
				return true;
			case ShaderOperation.Stl:
				EmitLocalStore();
				return true;
			case ShaderOperation.Lds:
				EmitLoad( ShaderSource.SharedWords );
				return true;
			case ShaderOperation.Sts:
				EmitSharedStore();
				return true;
			case ShaderOperation.Atoms:
				EmitSharedAtomic();
				return true;
			case ShaderOperation.Ldg:
				EmitGlobalLoad();
				return true;
			case ShaderOperation.Stg:
				EmitGlobalStore();
				return true;
			case ShaderOperation.Atom:
				EmitGlobalAtomic( _instruction.Field( 52, 4 ), _instruction.Field( 49, 3 ), _instruction.Rb, _instruction.Rd );
				return true;
			case ShaderOperation.Red:
				EmitGlobalAtomic( _instruction.Field( 23, 3 ), _instruction.Field( 20, 3 ), _instruction.Rd, ShaderInstruction.ZeroRegister );
				return true;
			case ShaderOperation.Bar:
				EmitBarrier();
				return true;
			case ShaderOperation.Membar:
				if ( _shader.Stage == ShaderStage.Compute )
					Line( "AllMemoryBarrier();" );
				return true;
			default:
				return false;
		}
	}

	private void EmitBarrier()
	{
		if ( _shader.Stage != ShaderStage.Compute || _instruction.Field( 32, 3 ) != 0 )
			Miss( "Barrier mode" );
		else
			Line( "GroupMemoryBarrierWithGroupSync();" );
	}

	private string ReadAddress() => Temporary( "uint", $"{Register( _instruction.Ra )} + {Number( (uint)_instruction.Offset24 )}" );

	private static string GetShift( string address ) => $"(({address} & 3u) * 8u)";

	private static string GetSmallMask( int size ) => size < 2 ? "0xFFu" : "0xFFFFu";

	private string ReadSource( int index ) => Register( _instruction.Rd == ShaderInstruction.ZeroRegister ? ShaderInstruction.ZeroRegister : _instruction.Rd + index );

	private static string ExtractSmall( string value, int size, string shift ) => size switch
	{
		0 => $"(({value} >> {shift}) & 0xFFu)",
		1 => $"uint(int(({value} >> {shift}) << 24) >> 24)",
		2 => $"(({value} >> {shift}) & 0xFFFFu)",
		_ => $"uint(int(({value} >> {shift}) << 16) >> 16)",
	};

	private void EmitLoad( string words )
	{
		int size = _instruction.AccessSize;
		string address = ReadAddress();
		_usesLocalMemory |= _instruction.Operation == ShaderOperation.Ldl;
		_shader.UsesSharedMemory |= _instruction.Operation == ShaderOperation.Lds;
		for ( int i = 0; i < _instruction.AccessWords; i++ )
		{
			string value = $"{words}[({address} >> 2) + {i}]";
			Write( _instruction.Rd + i, size < WordAccess ? ExtractSmall( value, size, GetShift( address ) ) : value );
		}
	}

	private void EmitLocalStore()
	{
		int size = _instruction.AccessSize;
		string address = ReadAddress();
		_usesLocalMemory = true;
		if ( size < WordAccess )
		{
			string target = $"local[{address} >> 2]";
			string mask = GetSmallMask( size );
			string shift = GetShift( address );
			Line( $"{target} = {target} & ~({mask} << {shift}) | ({Register( _instruction.Rd )} & {mask}) << {shift};" );
			return;
		}

		for ( int i = 0; i < _instruction.AccessWords; i++ )
			Line( $"local[({address} >> 2) + {i}] = {ReadSource( i )};" );
	}

	private void EmitSharedStore()
	{
		int size = _instruction.AccessSize;
		string address = ReadAddress();
		_shader.UsesSharedMemory = true;
		if ( size < WordAccess )
		{
			StoreSmall( $"{ShaderSource.SharedWords}[{address} >> 2]", size, GetShift( address ) );
			return;
		}

		for ( int i = 0; i < _instruction.AccessWords; i++ )
			Line( $"{ShaderSource.SharedWords}[({address} >> 2) + {i}] = {ReadSource( i )};" );
	}

	private void StoreSmall( string target, int size, string shift )
	{
		string mask = GetSmallMask( size );
		Line( $"InterlockedAnd( {target}, ~({mask} << {shift}) );" );
		Line( $"InterlockedOr( {target}, ({Register( _instruction.Rd )} & {mask}) << {shift} );" );
	}

	private void EmitSharedAtomic()
	{
		int offset = _instruction.Field( 30, 22 ) << 10 >> 10;
		_shader.UsesSharedMemory = true;
		if ( !TryGetAtomic( _instruction.Field( 52, 4 ), _instruction.Field( 28, 2 ), out string function ) )
			return;

		string before = Declare( "uint", LocalPrefix.ToString() );
		EmitAtomic( function, $"{ShaderSource.SharedWords}[({Register( _instruction.Ra )} >> 2) + {Number( (uint)offset )}]", Register( _instruction.Rb ), before );
		Write( _instruction.Rd, before );
	}

	private bool TryGetAtomic( int operation, int type, out string function )
	{
		const int Signed = 1;

		function = operation switch
		{
			0 => "InterlockedAdd",
			1 => type == Signed ? "min" : "InterlockedMin",
			2 => type == Signed ? "max" : "InterlockedMax",
			5 => "InterlockedAnd",
			6 => "InterlockedOr",
			7 => "InterlockedXor",
			8 => "InterlockedExchange",
			_ => null,
		};
		if ( function is not null && type <= Signed )
			return true;

		Miss( $"Atomic operation {operation} of type {type}" );
		return false;
	}

	private void EmitAtomic( string function, string target, string value, string before )
	{
		if ( function is not ("min" or "max") )
		{
			Line( $"{function}( {target}, {value}, {before} );" );
			return;
		}

		Line( $"{before} = {target};" );
		Line( "for ( ;; )" );
		Line( "{" );
		Line( "uint found = 0u;" );
		Line( $"InterlockedCompareExchange( {target}, {before}, uint( {function}( int( {before} ), int( {value} ) ) ), found );" );
		Line( $"if ( found == {before} ) break;" );
		Line( $"{before} = found;" );
		Line( "}" );
	}

	private string Declare( string type, string prefix )
	{
		string name = NewName( prefix );
		Line( $"{type} {name} = 0u;" );
		return name;
	}

	private void EmitGlobalLoad()
	{
		int size = _instruction.AccessSize;
		if ( !TryFindGlobal( _instruction.Offset24, _instruction.Has( 45 ), isWritten: false, out GlobalWord word ) )
		{
			for ( int i = 0; i < _instruction.AccessWords; i++ )
				Write( _instruction.Rd + i, "0u" );
			return;
		}

		for ( int i = 0; i < _instruction.AccessWords; i++ )
		{
			string value = $"ReadStorage( {word.Storage}, ({word.Offset} >> 2) + {i} )";
			Write( _instruction.Rd + i, size < WordAccess ? ExtractSmall( value, size, GetShift( word.Offset ) ) : value );
		}
	}

	private void EmitGlobalStore()
	{
		int size = _instruction.AccessSize;
		if ( !TryFindGlobal( _instruction.Offset24, _instruction.Has( 45 ), isWritten: true, out GlobalWord word ) )
			return;

		for ( int i = 0; i < _instruction.AccessWords; i++ )
		{
			string target = $"Heap[{word.Storage}.x + ({word.Offset} >> 2) + {i}]";
			Line( $"if ( ({word.Offset} >> 2) + {i} < {word.Storage}.y )" );
			Line( "{" );
			if ( size < WordAccess )
				StoreSmall( target, size, GetShift( word.Offset ) );
			else
				Line( $"{target} = {ReadSource( i )};" );
			Line( "}" );
		}
	}

	private void EmitGlobalAtomic( int operation, int type, int source, int destination )
	{
		int offset = _instruction.Field( 28, 20 ) << 12 >> 12;
		if ( !TryGetAtomic( operation, type, out string function ) )
			return;
		if ( !TryFindGlobal( offset, _instruction.Has( 48 ), isWritten: true, out GlobalWord word ) )
		{
			Write( destination, "0u" );
			return;
		}

		string before = Declare( "uint", LocalPrefix.ToString() );
		Line( $"if ( {word.Offset} >> 2 < {word.Storage}.y )" );
		Line( "{" );
		EmitAtomic( function, $"Heap[{word.Storage}.x + ({word.Offset} >> 2)]", Register( source ), before );
		Line( "}" );
		Write( destination, before );
	}

	private bool TryFindGlobal( int offset, bool isWide, bool isWritten, out GlobalWord word )
	{
		word = default;
		if ( isWritten && _shader.Stage is not (ShaderStage.Compute or ShaderStage.Vertex) )
		{
			Miss( "Global memory store in a draw" );
			return false;
		}

		List<int> sources = FindStorages();
		if ( sources.Count == 0 )
		{
			Miss( "Global memory without a storage buffer" );
			return false;
		}

		int[] storages = sources.Select( AddStorage ).ToArray();
		if ( isWritten )
			_shader.WrittenStorages.UnionWith( storages );

		string low = Register( _instruction.Ra );
		if ( storages.Length == 1 )
		{
			word = new GlobalWord( $"s{storages[0]}", Temporary( "uint", $"{low} - {Uniform( 0, sources[0] )} + {Number( (uint)offset )}" ) );
			return true;
		}

		string high = isWide && _instruction.Ra != ShaderInstruction.ZeroRegister ? Register( _instruction.Ra + 1 ) : "0u";
		string address = Temporary( "uint2", $"AddOffset( uint2( {low}, {high} ), {offset} )" );
		word = new GlobalWord( Declare( "uint2", "storage" ), Declare( "uint", "offset" ) );
		for ( int i = 0; i < storages.Length; i++ )
		{
			string start = $"uint2( {Uniform( 0, sources[i] )}, {Uniform( 0, sources[i] + 1 )} )";
			Line( $"{(i > 0 ? "else " : "")}if ( IsWithin( {address}, {start}, s{storages[i]}.y ) )" );
			Line( $"{{ {word.Storage} = s{storages[i]}; {word.Offset} = {address}.x - {Uniform( 0, sources[i] )}; }}" );
		}

		return true;
	}

	private int AddStorage( int source )
	{
		int storage = _shader.Storages.IndexOf( source );
		if ( storage >= 0 )
			return storage;

		_shader.Storages.Add( source );
		return _shader.Storages.Count - 1;
	}
}
