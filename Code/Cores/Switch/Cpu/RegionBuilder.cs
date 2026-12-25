namespace Emulotl.Switch;

public sealed class RegionBuilder
{
	private const int SectionLength = 16;
	private const int SectionWeight = 32;
	private const int InlineWeight = 24;
	private const int MethodWeight = 48;
	private const int MaxHeight = 8;
	private const int FlagSearch = 32;
	private const int None = -1;
	private const int StubLength = 4;
	private const ulong All = ulong.MaxValue;

	private static readonly Type[] _quads = [typeof( Quad<,,,> ), typeof( QuadGroup<,,,> )];
	private static readonly Type[] _entryGroups = [typeof( EntryGroup1<,,,,> ), typeof( EntryGroup2<,,,,> ), typeof( EntryGroup3<,,,,> )];
	private static readonly Type[] _nexts =
	[
		typeof( Next1<,> ), typeof( Next2<,> ), typeof( Next3<,> ), typeof( Next4<,> ),
		typeof( Next5<,> ), typeof( Next6<,> ), typeof( Next7<,> ), typeof( Next8<,> ),
	];
	private static readonly Type[] _forks =
	[
		typeof( Fork1<,,,> ), typeof( Fork2<,,,> ), typeof( Fork3<,,,> ), typeof( Fork4<,,,> ),
		typeof( Fork5<,,,> ), typeof( Fork6<,,,> ), typeof( Fork7<,,,> ), typeof( Fork8<,,,> ),
	];
	private static readonly Type[] _meets =
	[
		typeof( Meet1<,,> ), typeof( Meet2<,,> ), typeof( Meet3<,,> ), typeof( Meet4<,,> ),
		typeof( Meet5<,,> ), typeof( Meet6<,,> ), typeof( Meet7<,,> ), typeof( Meet8<,,> ),
	];
	private static readonly Type[] _cycles =
	[
		typeof( Cycle1<,> ), typeof( Cycle2<,> ), typeof( Cycle3<,> ), typeof( Cycle4<,> ),
		typeof( Cycle5<,> ), typeof( Cycle6<,> ), typeof( Cycle7<,> ), typeof( Cycle8<,> ),
	];

	private sealed record Node( int Weight, int Height, ulong Written, Func<ulong, Type> Emit );

	private sealed record Section( List<(Type Type, Inst Inst)> Operations, bool IsSeparate );

	private readonly BasicBlock[] _sources;
	private readonly BasicBlock[] _blocks;
	private readonly bool _isHot;
	private readonly GuestMemory _memory;
	private readonly ArmDecoder _decoder;
	private readonly CodeCache _code;
	private readonly ControlFlow _flow;
	private readonly int[] _numbers;
	private readonly List<(int, Inst)> _shared = new();
	private readonly Dictionary<int, Node> _heads = new();
	private readonly HashSet<Type> _separate = new();
	private bool _isTooDeep;

	public RegionBuilder( BasicBlock[] blocks, bool isHot, GuestMemory memory, ArmDecoder decoder, CodeCache code )
	{
		_sources = blocks;
		_blocks = new LeafInliner( blocks, isHot, memory, decoder ).Blocks;
		_isHot = isHot;
		_memory = memory;
		_decoder = decoder;
		_code = code;
		_flow = new ControlFlow( _blocks );
		_numbers = new int[_blocks.Length];
	}

	public Region Build()
	{
		List<int> order = new( _flow.Entries );
		for ( int i = 0; i < _blocks.Length; i++ )
		{
			if ( IsHead( i ) && !order.Contains( i ) )
				order.Add( i );
		}

		int entries = order.Count;
		for ( int i = 0; i < _blocks.Length; i++ )
		{
			if ( !order.Contains( i ) )
				order.Add( i );
		}

		for ( int i = 0; i < order.Count; i++ )
			_numbers[order[i]] = i;

		List<Node> nodes = new();
		foreach ( int entry in _flow.Entries )
			nodes.Add( BuildTree( entry, null ) );
		for ( int i = nodes.Count; i < entries; i++ )
			nodes.Add( _heads[order[i]] );

		while ( nodes.Sum( node => node.Weight ) > MethodWeight && nodes.MaxBy( node => node.Weight ) is { Weight: > 1 } heaviest )
			nodes[nodes.IndexOf( heaviest )] = Separate( heaviest );

		Type tree = JoinEntries( nodes.ConvertAll( node => node.Emit( 0 ) ) );
		Region region = TypeTree.Create<Region>( typeof( Region<,> ), tree, Constant( entries ) );
		region.Parts = _separate.Chunk( 4 ).Select( MakeParts ).ToArray();
		region.Targets = order.Select( i => LeafInliner.GetAddress( _blocks[i].Start ) ).ToArray();
		region.Shared = _shared.ToArray();
		region.Blocks = order.Where( i => i < _sources.Length ).Select( i => _sources[i] ).ToArray();
		region.Entries = entries;
		region.IsHot = _isHot;
		return region;
	}

	private static Type Constant( long value ) => ArmDecoder.Constant( (ulong)value );

	private static Type JoinEntries( List<Type> blocks )
	{
		if ( blocks.Count == 1 )
			return TypeTree.Make( typeof( Entry<> ), blocks[0] );

		List<Type> entries = JoinEntries( typeof( Entries<,,,,> ), 1, blocks );
		for ( int level = 0; entries.Count > 1; level++ )
			entries = JoinEntries( _entryGroups[level], 4 << 2 * level, entries );
		return entries[0];
	}

	private static List<Type> JoinEntries( Type definition, int span, List<Type> entries )
		=> entries.Chunk( 4 ).Select( ( part, i ) => TypeTree.Make( definition, [Constant( 4 * span * i ), .. Fill( part, typeof( NoBlock ) )] ) ).ToList();

	private bool IsHead( int index )
	{
		if ( _flow.IsLoop( index ) )
			return true;

		foreach ( BasicBlock block in _blocks )
		{
			if ( block.Flow == Flow.Call && block.End == _blocks[index].Start )
				return true;
		}

		return false;
	}

	private Node BuildTree( int index, HeldLoop loop )
	{
		Node node = BuildBlock( index, 0, loop );
		if ( _flow.IsLoop( index ) )
		{
			node = Raise( node, loop );
			Node body = node;
			node = new Node( body.Weight, body.Height + 1, body.Written, known => TypeTree.Make( _cycles[body.Height], body.Emit( known & ~body.Written ), Constant( _numbers[index] ) ) );
			if ( loop == null )
				_heads[index] = node = TryHold( index, node, out Node held ) ? held : Separate( node );
		}

		foreach ( int next in _flow.GetBeyond( index ) )
			node = Meet( node, next, loop );
		return node;
	}

	private Node BuildBlock( int index, int length, HeldLoop loop )
	{
		BasicBlock block = _blocks[index];
		Inst[] insts = block.Insts;
		Type[] types = BindBlock( block, loop );
		int back = block.Flow == Flow.Call ? _flow.Find( block.End ) : None;
		if ( back >= 0 )
			types[^1] = GetTarget( types[^1] );
		if ( back >= 0 && TryGetStub( insts[^1], out Inst[] stub ) )
		{
			insts = [.. insts, .. stub];
			types = [.. types, .. stub.Select( inst => Bind( inst.Op.Type, inst, false, loop, false ) )];
		}

		length += insts.Length;
		bool isJump = block.Flow is Flow.Jump or Flow.Conditional;
		(List<Section> body, int weight) = BuildBody( insts, types, isJump ? types.Length - 1 : types.Length, loop != null );
		ulong written = loop == null ? GetWritten( insts, types ) : 0;
		Node node;
		if ( back >= 0 )
		{
			Node next = _flow.IsNested( index, back ) ? BuildBlock( back, 0, loop ) : Leave( _numbers[back], 0 );
			int call = _code.ReserveLink();
			Type caller = _isHot ? typeof( CallInlineThen<,,,,> ) : typeof( CallThen<,,,,> );
			node = new Node( weight + 2, 0, All, known => TypeTree.Make( caller,
				EmitBody( body, loop != null, ref known ), Constant( length ), ArmDecoder.Constant( block.End ), Constant( call ), next.Emit( 0 ) ) );
		}
		else if ( block.Flow == Flow.Conditional )
		{
			Node taken = Raise( Follow( index, insts[^1].Imm, length, loop ), loop );
			Node other = Raise( Follow( index, block.End, length, loop ), loop );
			if ( loop == null )
				Fit( ref taken, ref other, weight );
			int height = Math.Max( taken.Height, other.Height );
			node = new Node( weight + taken.Weight + other.Weight, height + 1, written | taken.Written | other.Written, known =>
			{
				Type first = EmitBody( body, loop != null, ref known );
				Type condition = Keep( types[^1], insts[^1], loop != null, ref known );
				return TypeTree.Make( _forks[height], first, condition, taken.Emit( known ), other.Emit( known ) );
			} );
		}
		else
		{
			Node next = block.Flow is Flow.Jump or Flow.None ? Follow( index, isJump ? insts[^1].Imm : block.End, length, loop ) : Leave( Region.Leave, length );
			node = body.Count == 0 ? next : Then( body, weight, written, Raise( next, loop ), loop );
		}

		foreach ( int next in _flow.GetAfter( index ) )
			node = Meet( node, next, loop );
		if ( loop == null && !_flow.IsLoop( index ) && IsHead( index ) && !_flow.Entries.Contains( index ) )
			_heads[index] = node = Separate( node );
		return node;
	}

	private static Type GetTarget( Type call )
	{
		TypeTree.TryGet( call, out TypeTree.Node node );
		return TypeTree.Make( node.Definition == typeof( CallTo<,> ) ? typeof( JumpTo<> ) : typeof( JumpRegister<> ), node.Arguments[0] );
	}

	private bool TryGetStub( in Inst call, out Inst[] stub )
	{
		stub = null;
		ulong address = call.Imm;
		if ( !LeafInliner.IsDirectCall( call ) || !_memory.IsMapped( address ) || !_memory.IsMapped( address + StubLength * 4 - 1 ) )
			return false;

		uint page = _memory.Read32( address );
		uint load = _memory.Read32( address + 4 );
		uint add = _memory.Read32( address + 8 );
		if ( (page & 0x9F00001F) != 0x90000010 || (load & 0xFFC003FF) != 0xF9400211 || (add & 0xFFC003FF) != 0x91000210 || _memory.Read32( address + 12 ) != 0xD61F0220 )
			return false;

		stub = new Inst[StubLength];
		for ( int i = 0; i < StubLength; i++, address += 4 )
			stub[i] = _decoder.Decode( _memory.Read32( address ), address );
		return true;
	}

	private Node Then( List<Section> body, int weight, ulong written, Node next, HeldLoop loop )
	{
		if ( loop == null && weight + next.Weight > MethodWeight && next.Weight > 1 )
			next = Separate( next );
		return new Node( weight + next.Weight, next.Height + 1, written | next.Written,
			known => TypeTree.Make( _nexts[next.Height], EmitBody( body, loop != null, ref known ), next.Emit( known ) ) );
	}

	private Node Meet( Node node, int next, HeldLoop loop )
	{
		Node after = Raise( BuildTree( next, loop ), loop );
		node = Raise( node, loop );
		if ( loop == null )
			Fit( ref node, ref after, 0 );
		int height = Math.Max( node.Height, after.Height );
		return new Node( node.Weight + after.Weight, height + 1, node.Written | after.Written,
			known => TypeTree.Make( _meets[height], node.Emit( known ), Constant( _numbers[next] ), after.Emit( known & ~node.Written ) ) );
	}

	private Node Follow( int index, ulong address, int length, HeldLoop loop )
	{
		int next = _flow.Find( address );
		if ( next >= 0 )
			return _flow.IsNested( index, next ) ? BuildBlock( next, length, loop ) : Leave( _numbers[next], length );

		return new Node( 1, 0, 0, _ => TypeTree.Make( typeof( LeaveTo<,> ), ArmDecoder.Constant( address ), Constant( length ) ) );
	}

	private static Node Leave( int target, int length ) => new( 1, 0, 0, _ => TypeTree.Make( typeof( Leave<,> ), Constant( target ), Constant( length ) ) );

	private Node Separate( Node node )
	{
		Type type = null;
		return new Node( 1, 0, node.Written, _ => type ??= MakeSeparate( typeof( Apart<> ), node.Emit( 0 ) ) );
	}

	private Node Raise( Node node, HeldLoop loop )
	{
		if ( node.Height < MaxHeight )
			return node;
		if ( loop == null )
			return Separate( node );

		_isTooDeep = true;
		return node with { Height = 0 };
	}

	private void Fit( ref Node a, ref Node b, int weight )
	{
		while ( weight + a.Weight + b.Weight > MethodWeight && Math.Max( a.Weight, b.Weight ) > 1 )
		{
			if ( a.Weight >= b.Weight )
				a = Separate( a );
			else
				b = Separate( b );
		}
	}

	private bool TryHold( int header, Node plain, out Node held )
	{
		held = null;
		if ( !_isHot )
			return false;

		HashSet<int> members = _flow.GetLoop( header );
		if ( members.Any( i => _blocks[i].Flow == Flow.Call ) || members.Sum( i => _blocks[i].Insts.Length ) > HeldLoop.MaxLength )
			return false;

		HeldLoop loop = new( members.OrderBy( i => i == header ? -1 : i ).Select( i => _blocks[i] ).ToArray() );
		if ( !loop.IsUseful )
			return false;

		_isTooDeep = false;
		Node body = BuildBlock( header, 0, loop );
		if ( _isTooDeep )
			return false;

		(Type enter, Type leave) = loop.GetMoves();
		Type type = MakeSeparate( typeof( Loop<,,,,,> ), body.Emit( 0 ), Constant( _numbers[header] ), enter, leave, loop.GetCondition(), plain.Emit( 0 ) );
		held = new Node( 1, 0, plain.Written, _ => type );
		return true;
	}

	private Type[] BindBlock( BasicBlock block, HeldLoop loop )
	{
		Inst[] insts = block.Insts;
		Type[] types = new Type[insts.Length];
		bool isLive = block.Flow switch
		{
			Flow.Call => false,
			Flow.Indirect => insts[^1].N != ArmThread.LR,
			Flow.Jump => ReadsFlags( insts[^1].Imm, FlagSearch ),
			Flow.Conditional => ReadsFlags( insts[^1].Imm, FlagSearch ) || ReadsFlags( block.End, FlagSearch ),
			Flow.None => ReadsFlags( block.End, FlagSearch ),
			_ => true,
		};

		bool isEscaping = isLive;
		int end = insts.Length;
		for ( int i = insts.Length - 1; i >= 0; i-- )
		{
			ref readonly Inst inst = ref insts[i];
			Type type = inst.Op.Type;
			if ( inst.Flow == Flow.Conditional )
			{
				TypeTree.TryGet( type, out TypeTree.Node jump );
				type = jump.Arguments[0];
			}

			types[i] = inst.Op.IsShared ? Share( inst ) : Bind( type, inst, isLive, loop, false );
			if ( inst.WritesFlags )
			{
				if ( isLive && !isEscaping )
					FlagFusion.Apply( insts, types, i, end );
				isLive = false;
				isEscaping = false;
				end = i + 1;
			}

			isLive |= inst.ReadsFlags;
		}

		return types;
	}

	private bool ReadsFlags( ulong address, int length )
	{
		address = LeafInliner.GetAddress( address );
		for ( ; length > 0; length-- )
		{
			if ( !_memory.IsMapped( address ) )
				return true;

			Inst inst = _decoder.Decode( _memory.Read32( address ), address );
			if ( inst.ReadsFlags )
				return true;
			if ( inst.WritesFlags )
				return false;

			switch ( inst.Flow )
			{
				case Flow.Call:
					return false;
				case Flow.Indirect:
					return inst.N != ArmThread.LR;
				case Flow.Exit:
					return true;
				case Flow.Jump:
					address = inst.Imm;
					continue;
				case Flow.Conditional:
					length /= 2;
					if ( ReadsFlags( inst.Imm, length ) )
						return true;
					break;
			}

			address += 4;
		}

		return true;
	}

	private static (List<Section> Sections, int Weight) BuildBody( Inst[] insts, Type[] types, int count, bool isHeld )
	{
		List<Section> sections = new();
		List<(Type, Inst)> operations = new();
		int weight = 0;
		for ( int i = 0; i < count; i++ )
		{
			if ( types[i] == typeof( Nothing ) )
				continue;

			int added = insts[i].Op.Weight;
			if ( operations.Count == SectionLength || weight + added > SectionWeight )
			{
				sections.Add( new Section( operations, true ) );
				operations = new();
				weight = 0;
			}

			operations.Add( (types[i], insts[i]) );
			weight += added;
		}

		if ( operations.Count == 0 )
			return (sections, sections.Count);
		if ( sections.Count == 0 )
			return ([new Section( operations, !isHeld && weight > InlineWeight )], isHeld ? 0 : weight > InlineWeight ? 1 : weight);

		sections.Add( new Section( operations, true ) );
		return (sections, isHeld ? 0 : sections.Count);
	}

	private Type EmitBody( List<Section> body, bool isHeld, ref ulong known )
	{
		if ( body.Count == 0 )
			return typeof( Nothing );

		List<Type> sections = new();
		ulong[][] unsaved = isHeld ? null : FindUnsaved( body );
		for ( int i = 0; i < body.Count; i++ )
		{
			Section section = body[i];
			bool isSeparate = section.IsSeparate && !isHeld;
			ulong inside = isSeparate ? 0 : known;
			List<Type> operations = new();
			for ( int j = 0; j < section.Operations.Count; j++ )
			{
				(Type type, Inst inst) = section.Operations[j];
				if ( isSeparate )
					known &= ~GetWritten( type, inst );
				operations.Add( isHeld ? ShortForms.Apply( type ) : KeptRegisters.Apply( type, inst, _isHot, unsaved[i][j], ref inside ) );
			}

			if ( !isSeparate )
				known = inside;
			Type joined = Join( operations );
			sections.Add( isSeparate ? Separate( joined ) : joined );
		}

		if ( isHeld )
			return TypeTree.Balance( TypeTree.Both, typeof( Nothing ), sections );
		while ( sections.Count > SectionLength )
			sections = sections.Chunk( SectionLength ).Select( part => Separate( Join( part.ToList() ) ) ).ToList();
		return Join( sections );
	}

	private ulong[][] FindUnsaved( List<Section> body )
	{
		ulong[][] unsaved = new ulong[body.Count][];
		ulong needed = All;
		for ( int i = body.Count - 1; i >= 0; i-- )
		{
			List<(Type Type, Inst Inst)> operations = body[i].Operations;
			unsaved[i] = new ulong[operations.Count];
			ulong exposed = 0;
			for ( int j = operations.Count - 1; j >= 0; j-- )
			{
				KeptRegisters.Access access = KeptRegisters.Measure( operations[j].Type, operations[j].Inst, _isHot );
				unsaved[i][j] = access.Set & ~needed;
				needed = needed & ~access.Set | access.Touched;
				exposed = exposed & ~access.Set | access.Read;
			}

			needed |= exposed;
		}

		return unsaved;
	}

	private Type Keep( Type type, in Inst inst, bool isHeld, ref ulong known ) => isHeld ? type : KeptRegisters.Apply( type, inst, _isHot, 0, ref known );

	private ulong GetWritten( Type type, in Inst inst )
	{
		KeptRegisters.Access access = KeptRegisters.Measure( type, inst, _isHot );
		return access.Set | access.Lost;
	}

	private ulong GetWritten( Inst[] insts, Type[] types )
	{
		ulong written = 0;
		for ( int i = 0; i < insts.Length; i++ )
			written |= GetWritten( types[i], insts[i] );
		return written;
	}

	private Type Separate( Type type ) => MakeSeparate( typeof( Section<> ), type );

	private Type MakeSeparate( Type definition, params Type[] arguments )
	{
		Type type = TypeTree.Make( definition, arguments );
		_separate.Add( type );
		return type;
	}

	private Type Share( in Inst inst )
	{
		int place = _code.ReserveShared();
		_shared.Add( (place, inst) );
		return TypeTree.Make( typeof( RunShared<> ), Constant( place ) );
	}

	private static Type Join( List<Type> operations )
	{
		foreach ( Type definition in _quads )
		{
			if ( operations.Count == 1 )
				break;
			operations = operations.Chunk( 4 ).Select( part => part.Length == 1 ? part[0] : TypeTree.Make( definition, Fill( part, typeof( Nothing ) ) ) ).ToList();
		}

		return operations[0];
	}

	private static Parts MakeParts( Type[] parts ) => TypeTree.Create<Parts>( typeof( Parts<,,,> ), Fill( parts, typeof( NoPart ) ) );

	private static Type[] Fill( Type[] parts, Type empty )
	{
		Type[] filled = new Type[4];
		Array.Fill( filled, empty );
		parts.CopyTo( filled, 0 );
		return filled;
	}

	private Type Bind( Type type, in Inst inst, bool flags, HeldLoop loop, bool isSingle )
	{
		if ( HeldLoop.TryGetRegister( type, inst, out int register ) ) return KeptRegisters.MakePlace( register );
		if ( type == typeof( Access8 ) ) return _isHot ? type : typeof( Far8 );
		if ( type == typeof( Access16 ) ) return _isHot ? type : typeof( Far16 );
		if ( type == typeof( Access32 ) ) return _isHot ? type : typeof( Far32 );
		if ( type == typeof( Access64 ) ) return _isHot ? type : typeof( Far64 );
		if ( type == typeof( Imm ) ) return ArmDecoder.Constant( inst.Imm );
		if ( type == typeof( Imm2 ) ) return ArmDecoder.Constant( inst.Imm2 );
		if ( type == typeof( SetFlags ) ) return flags ? type : typeof( KeepFlags );
		if ( !TypeTree.TryGet( type, out TypeTree.Node node ) ) return type;

		isSingle = HeldLoop.IsSingle( node, inst, isSingle );
		Type[] arguments = new Type[node.Arguments.Length];
		bool changed = false;
		for ( int i = 0; i < arguments.Length; i++ )
		{
			Type argument = node.Arguments[i];
			Type held = null;
			if ( HeldLoop.TryGetRegister( argument, inst, out register ) )
				held = loop == null ? KeptRegisters.MakeMark( register, HeldLoop.IsTarget( argument, node.Definition ) ) : loop.Hold( node, i, register, isSingle );
			arguments[i] = held ?? Bind( argument, inst, flags, loop, isSingle );
			changed |= arguments[i] != argument;
		}

		if ( loop != null && HeldLoop.TryGetForm( node.Definition, isSingle, arguments, out Type form ) )
			return form;
		return changed ? TypeTree.Make( node.Definition, arguments ) : type;
	}
}
