namespace Emulotl.Switch;

public sealed partial class ShaderTranslator
{
	private readonly record struct RegisterUse( ShaderBlock Block, int Index, int Register );

	private sealed class StorageSearch
	{
		public Dictionary<RegisterUse, bool> Uses { get; } = new();
		public HashSet<int> Sources { get; } = new();
	}

	private List<int> FindStorages()
	{
		StorageSearch search = new();
		Trace( search, new RegisterUse( _block, _block.Instructions.IndexOf( _instruction ), _instruction.Ra ), _instruction );
		return search.Sources.Order().ToList();
	}

	private bool Trace( StorageSearch search, in RegisterUse use, ShaderInstruction? user = null )
	{
		if ( use.Register == ShaderInstruction.ZeroRegister )
			return false;
		if ( search.Uses.TryGetValue( use, out bool isKnown ) )
			return isKnown;

		search.Uses[use] = true;
		return search.Uses[use] = TraceDefinitions( search, use, user );
	}

	private bool TraceDefinitions( StorageSearch search, in RegisterUse use, ShaderInstruction? user )
	{
		bool isFound = false;
		bool isSameCondition = user is not null;
		for ( int i = use.Index - 1; i >= 0; i-- )
		{
			ShaderInstruction definition = use.Block.Instructions[i];
			isSameCondition &= !WritesPredicate( definition.Operation );
			if ( !definition.Writes( use.Register ) )
				continue;

			isFound |= TraceDefinition( search, use with { Index = i }, definition );
			if ( !definition.IsConditional || isSameCondition && definition.HasConditionOf( user.Value ) )
				return isFound;
		}

		foreach ( ShaderBlock source in use.Block.Sources )
			isFound |= Trace( search, new RegisterUse( source, source.Instructions.Count, use.Register ) );
		return isFound;
	}

	private bool TraceDefinition( StorageSearch search, RegisterUse use, in ShaderInstruction definition )
	{
		if ( TryGetStorageUniform( definition, use.Register - definition.Rd, out int source ) )
		{
			search.Sources.Add( source );
			return true;
		}

		bool isRegister = definition.Form == OperandForm.Register;
		switch ( definition.Operation )
		{
			case ShaderOperation.Mov:
				return isRegister && Trace( search, use with { Register = definition.Rb }, definition );
			case ShaderOperation.Iscadd or ShaderOperation.Lea:
				return isRegister && Trace( search, use with { Register = definition.Rb }, definition );
			case ShaderOperation.Iadd or ShaderOperation.Iadd32 or ShaderOperation.Iadd3:
				return Trace( search, use with { Register = definition.Ra }, definition )
					|| isRegister && Trace( search, use with { Register = definition.Rb }, definition )
					|| definition.Operation == ShaderOperation.Iadd3 && Trace( search, use with { Register = definition.Rc }, definition );
			case ShaderOperation.Sel:
				bool isFirst = Trace( search, use with { Register = definition.Ra }, definition );
				return isRegister && Trace( search, use with { Register = definition.Rb }, definition ) || isFirst;
			case ShaderOperation.Ldl or ShaderOperation.Lds:
				return TraceStores( search, definition, use.Register - definition.Rd );
			default:
				return false;
		}
	}

	private bool TraceStores( StorageSearch search, in ShaderInstruction load, int word )
	{
		bool isFound = false;
		ShaderOperation operation = load.Operation == ShaderOperation.Ldl ? ShaderOperation.Stl : ShaderOperation.Sts;
		int offset = load.Offset24 + word * 4;
		foreach ( ShaderBlock block in _graph.Ordered )
		{
			for ( int i = 0; i < block.Instructions.Count; i++ )
			{
				ShaderInstruction store = block.Instructions[i];
				if ( store.Operation != operation || store.Rd == ShaderInstruction.ZeroRegister )
					continue;

				int distance = offset - store.Offset24;
				bool isSamePlace = distance >= 0 && distance < store.AccessWords * 4;
				bool isFixed = store.Ra == ShaderInstruction.ZeroRegister && load.Ra == ShaderInstruction.ZeroRegister;
				if ( isSamePlace )
					isFound |= Trace( search, new RegisterUse( block, i, store.Rd + distance / 4 ), store );
				else if ( !isFixed )
					isFound |= TraceWords( search, block, i, store );
			}
		}

		return isFound;
	}

	private bool TraceWords( StorageSearch search, ShaderBlock block, int index, in ShaderInstruction store )
	{
		bool isFound = false;
		for ( int i = 0; i < store.AccessWords; i++ )
			isFound |= Trace( search, new RegisterUse( block, index, store.Rd + i ), store );
		return isFound;
	}

	private static bool TryGetStorageUniform( in ShaderInstruction definition, int word, out int source )
	{
		const int SourceStep = 4;
		const int FirstSource = 0x44;

		source = definition.Field( 20, 14 );
		bool isUniform = TryGetUniform( definition, out UniformSource uniform );
		if ( isUniform )
			source = uniform.Offset + word;

		bool isSum = definition.Form == OperandForm.Uniform && definition.Operation
			is ShaderOperation.Iadd or ShaderOperation.Iadd3 or ShaderOperation.Iscadd or ShaderOperation.Lea;
		int slot = isUniform ? uniform.Slot : definition.Field( 34, 5 );
		return (isUniform || isSum) && slot == 0 && source >= FirstSource && source % SourceStep == 0;
	}
}
