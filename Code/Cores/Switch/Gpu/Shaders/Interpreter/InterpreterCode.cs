namespace Emulotl.Switch;

public enum OperandPlace : byte
{
	Constant,
	Register,
	Heap,
	Address,
}

public readonly record struct InterpreterOperand( OperandPlace Place, int Register, uint Word, bool IsNegated = false, bool IsAbsolute = false )
{
	public bool IsPlainRegister => Place == OperandPlace.Register && !IsNegated && !IsAbsolute;

	public InterpreterOperand Negate() => Place == OperandPlace.Constant ? this with { Word = Word ^ InterpreterCode.Negated } : this with { IsNegated = !IsNegated };

	public InterpreterOperand Clear() => Place == OperandPlace.Constant ? this with { Word = Word & ~InterpreterCode.Negated } : this with { IsNegated = false, IsAbsolute = true };

	public InterpreterOperand With( in InterpreterOperand use )
	{
		InterpreterOperand operand = use.IsAbsolute ? Clear() : this;
		return use.IsNegated ? operand.Negate() : operand;
	}
}

public sealed class InterpreterLabel
{
	public int Position { get; set; } = -1;
}

public sealed class InterpreterCode
{
	public const uint Negated = 1u << 31;
	public const uint FromHeap = 1u << 30;
	public const uint Absolute = 1u << 29;
	public const int BaseShift = 16;
	public const int LengthShift = 16;
	public const int TargetShift = 8;
	public const int UsedInputs = 1;
	public const int BlockRegister = 0;
	public const int UnusedRegister = 1;
	public const int FirstRegister = UnusedRegister + InterpreterOperation.WideResult;
	public const int RegisterCount = 240;

	private const int AllOutputs = -1;
	private const int AlphaTestedOutput = 0;
	private const int ReadsPerCopy = 3;
	private const int FirstConstant = UsedInputs + 1;

	private sealed class Instruction
	{
		public InterpreterOperation Operation;
		public int Target = -1;
		public InterpreterOperand[] Inputs;
		public InterpreterLabel Label;
		public bool IsRemoved;
	}

	private readonly record struct Interval( int First, int Size, int Start, int End );

	private readonly List<Instruction> _instructions = new();
	private readonly List<int> _sizes = new();
	private readonly List<(int Start, int End)> _loops = new();
	private int _output = AllOutputs;

	public int Position => _instructions.Count;

	public int AddRegisters( int size )
	{
		int first = _sizes.Count;
		_sizes.Add( size );
		for ( int i = 1; i < size; i++ )
			_sizes.Add( 0 );
		return first;
	}

	public void AddLoop( int start ) => _loops.Add( (start, Position - 1) );

	public void Mark( InterpreterLabel label ) => label.Position = Position;

	public void Add( InterpreterOperation operation, int target, InterpreterOperand[] inputs, InterpreterLabel label = null )
		=> _instructions.Add( new Instruction { Operation = operation, Target = target, Inputs = inputs, Label = label } );

	public bool TryTakeLast( string operation, int target, out InterpreterOperand[] inputs )
	{
		inputs = null;
		if ( Position == 0 || _instructions[^1] is not { } last || last.Target != target || last.Operation.Name != operation )
			return false;

		inputs = last.Inputs;
		_instructions.RemoveAt( Position - 1 );
		return true;
	}

	public bool WritesColor( int output )
		=> _instructions.Exists( instruction => instruction.Operation.Name == InterpreterOperation.Color && instruction.Inputs[0].Word == output );

	public InterpreterCode CopyForOutput( int output )
	{
		InterpreterCode copy = new() { _output = output };
		copy._sizes.AddRange( _sizes );
		copy._loops.AddRange( _loops );
		foreach ( Instruction instruction in _instructions )
			copy.Add( instruction.Operation, instruction.Target, [.. instruction.Inputs], instruction.Label );
		return copy;
	}

	public uint[] Assemble()
	{
		if ( _output != AllOutputs )
			KeepTestedAlpha();
		PropagateCopies();
		RemoveUnused();
		MergeCopies();
		return Encode( PlaceRegisters() );
	}

	private int[] CountWrites()
	{
		int[] counts = new int[_sizes.Count];
		foreach ( Instruction instruction in _instructions )
		{
			for ( int i = 0; i < GetSize( instruction ) && !instruction.IsRemoved; i++ )
				counts[instruction.Target + i]++;
		}

		return counts;
	}

	private static int GetSize( Instruction instruction ) => instruction.Operation.Result?.Size ?? 0;

	private int[] CountReads()
	{
		int[] counts = new int[_sizes.Count];
		foreach ( Instruction instruction in _instructions.Where( instruction => !instruction.IsRemoved ) )
		{
			foreach ( InterpreterOperand input in instruction.Inputs )
			{
				if ( input.Place != OperandPlace.Constant )
					counts[input.Register]++;
			}
		}

		return counts;
	}

	private void PropagateCopies()
	{
		int[] writes = CountWrites();
		int[] reads = CountReads();
		Dictionary<int, InterpreterOperand> copies = new();
		foreach ( Instruction instruction in _instructions )
		{
			for ( int i = 0; i < instruction.Inputs.Length; i++ )
				instruction.Inputs[i] = Resolve( instruction.Inputs[i], copies );

			if ( instruction.Operation.Name != InterpreterOperation.Move || writes[instruction.Target] != 1 )
				continue;

			InterpreterOperand source = instruction.Inputs[0];
			bool isFixed = source.Place == OperandPlace.Constant || writes[source.Register] == 1;
			if ( isFixed && (source.Place != OperandPlace.Heap || reads[instruction.Target] <= ReadsPerCopy) )
				copies[instruction.Target] = source;
		}
	}

	private static InterpreterOperand Resolve( in InterpreterOperand operand, Dictionary<int, InterpreterOperand> copies )
	{
		if ( operand.Place is OperandPlace.Constant or OperandPlace.Address || !copies.TryGetValue( operand.Register, out InterpreterOperand source ) )
			return operand;
		if ( operand.Place == OperandPlace.Register )
			return source.With( operand );
		return source.IsPlainRegister ? operand with { Register = source.Register } : operand;
	}

	private void KeepTestedAlpha()
	{
		foreach ( Instruction instruction in _instructions )
		{
			if ( instruction.Operation.Name == InterpreterOperation.Color && instruction.Inputs[0].Word != _output )
				instruction.Inputs.AsSpan( 1, InterpreterOperation.WideResult - 1 ).Fill( new InterpreterOperand( OperandPlace.Constant, 0, 0 ) );
		}
	}

	private void RemoveUnused()
	{
		Dictionary<int, HashSet<int>> labels = new();
		foreach ( Instruction instruction in _instructions )
		{
			if ( instruction.Label is not null )
				labels[instruction.Label.Position] = new HashSet<int>();
		}

		while ( MarkUnused( labels ) && _loops.Count > 0 ) { }
	}

	private bool MarkUnused( Dictionary<int, HashSet<int>> labels )
	{
		bool isChanged = false;
		int next = Position;
		HashSet<int> live = new();
		for ( int i = Position - 1; i >= 0; i-- )
		{
			Instruction instruction = _instructions[i];
			instruction.IsRemoved = !IsNeeded( instruction, i, next, live );
			if ( !instruction.IsRemoved )
			{
				next = i;
				if ( instruction.Operation.Name is InterpreterOperation.End or InterpreterOperation.Jump )
					live.Clear();
				if ( instruction.Label is not null )
					live.UnionWith( labels[instruction.Label.Position] );
				for ( int j = 0; j < GetSize( instruction ); j++ )
					live.Remove( instruction.Target + j );
				foreach ( InterpreterOperand input in instruction.Inputs )
				{
					if ( input.Place != OperandPlace.Constant )
						live.Add( input.Register );
				}
			}

			if ( labels.TryGetValue( i, out HashSet<int> known ) && !known.SetEquals( live ) )
			{
				labels[i] = [.. live];
				isChanged = true;
			}
		}

		return isChanged;
	}

	private bool IsNeeded( Instruction instruction, int position, int next, HashSet<int> live )
	{
		if ( instruction.Label is { } label )
			return label.Position <= position || label.Position > next;
		if ( instruction.Operation.Name == InterpreterOperation.Color )
			return _output == AllOutputs || instruction.Inputs[0].Word == AlphaTestedOutput || instruction.Inputs[0].Word == _output;
		if ( !instruction.Operation.IsPure )
			return true;

		bool isRead = false;
		for ( int i = 0; i < GetSize( instruction ); i++ )
			isRead |= live.Contains( instruction.Target + i );
		return isRead;
	}

	private void MergeCopies()
	{
		int[] writes = CountWrites();
		int[] reads = CountReads();
		int[] touches = new int[_sizes.Count];
		int[] producers = new int[_sizes.Count];
		HashSet<int> labels = _instructions.Where( instruction => instruction.Label is not null ).Select( instruction => instruction.Label.Position ).ToHashSet();
		int start = 0;
		for ( int i = 0; i < Position; i++ )
		{
			Instruction instruction = _instructions[i];
			if ( labels.Contains( i ) )
				start = i;
			if ( instruction.IsRemoved )
				continue;

			if ( instruction.Operation.Name == InterpreterOperation.Move && instruction.Inputs[0].IsPlainRegister )
			{
				int source = instruction.Inputs[0].Register;
				Instruction producer = _instructions[producers[source]];
				bool isMerged = writes[source] == 1 && reads[source] == 1 && producer.Target == source && !producer.Operation.IsWide
					&& producers[source] >= Math.Max( start, touches[instruction.Target] );
				if ( isMerged )
				{
					producer.Target = instruction.Target;
					producers[instruction.Target] = producers[source];
					touches[instruction.Target] = i + 1;
					instruction.IsRemoved = true;
					continue;
				}
			}

			foreach ( InterpreterOperand input in instruction.Inputs )
			{
				if ( input.Place != OperandPlace.Constant )
					touches[input.Register] = i + 1;
			}

			for ( int j = 0; j < GetSize( instruction ); j++ )
			{
				touches[instruction.Target + j] = i + 1;
				producers[instruction.Target + j] = i;
			}

			if ( instruction.Label is not null )
				start = i + 1;
		}
	}

	private int[] PlaceRegisters()
	{
		int[] places = new int[_sizes.Count];
		bool[] isTaken = new bool[RegisterCount];
		isTaken.AsSpan( 0, FirstRegister ).Fill( true );
		List<Interval> active = new();
		foreach ( Interval interval in FindIntervals().OrderBy( interval => interval.Start ) )
		{
			for ( int i = active.Count - 1; i >= 0; i-- )
			{
				if ( active[i].End > interval.Start )
					continue;

				isTaken.AsSpan( places[active[i].First], active[i].Size ).Clear();
				active.RemoveAt( i );
			}

			int place = FindPlace( isTaken, interval.Size );
			isTaken.AsSpan( place, interval.Size ).Fill( true );
			for ( int i = 0; i < interval.Size; i++ )
				places[interval.First + i] = place + i;
			active.Add( interval );
		}

		return places;
	}

	private static int FindPlace( bool[] isTaken, int size )
	{
		for ( int i = FirstRegister; i + size <= isTaken.Length; i++ )
		{
			if ( !isTaken.AsSpan( i, size ).Contains( true ) )
				return i;
		}

		throw new NotSupportedException( "Too many registers" );
	}

	private List<Interval> FindIntervals()
	{
		int[] owners = new int[_sizes.Count];
		for ( int i = 0; i < owners.Length; i++ )
			owners[i] = _sizes[i] > 0 ? i : owners[i - 1];

		int[] starts = new int[_sizes.Count];
		int[] ends = new int[_sizes.Count];
		Array.Fill( starts, -1 );
		for ( int i = 0; i < Position; i++ )
		{
			Instruction instruction = _instructions[i];
			if ( instruction.IsRemoved )
				continue;

			foreach ( InterpreterOperand input in instruction.Inputs )
			{
				if ( input.Place != OperandPlace.Constant )
					Use( owners[input.Register], i );
			}

			if ( instruction.Target >= 0 )
				Use( owners[instruction.Target], i );
		}

		List<Interval> intervals = new();
		for ( int i = 0; i < _sizes.Count; i++ )
		{
			if ( starts[i] >= 0 )
				intervals.Add( new Interval( i, _sizes[i], starts[i], Extend( starts[i], ends[i] ) ) );
		}

		return intervals;

		void Use( int register, int at )
		{
			if ( starts[register] < 0 )
				starts[register] = at;
			ends[register] = at;
		}
	}

	private int Extend( int start, int end )
	{
		foreach ( (int first, int last) in _loops )
		{
			if ( start < first && end >= first )
				end = Math.Max( end, last );
		}

		return end;
	}

	private uint[] Encode( int[] places )
	{
		int[] offsets = new int[Position + 1];
		uint usedInputs = 0;
		List<uint> constants = new();
		foreach ( Instruction instruction in _instructions )
		{
			if ( instruction.IsRemoved )
				continue;
			if ( instruction.Operation.Name == InterpreterOperation.Import )
				usedInputs |= 1u << (int)instruction.Inputs[0].Word;

			foreach ( InterpreterOperand input in instruction.Inputs )
			{
				uint word = input.Place == OperandPlace.Address ? (uint)places[input.Register] : input.Word;
				if ( input.Place is OperandPlace.Constant or OperandPlace.Address && !constants.Contains( word ) )
					constants.Add( word );
			}
		}

		int labels = FirstConstant + constants.Count;
		int next = labels + _instructions.Count( instruction => instruction.Label is not null );
		uint[] header = new uint[next];
		header[0] = (uint)next;
		header[UsedInputs] = usedInputs;
		constants.CopyTo( header, FirstConstant );
		for ( int i = 0; i < Position; i++ )
		{
			offsets[i] = next;
			next += GetLength( _instructions[i] );
		}

		offsets[Position] = next;
		uint[] block = new uint[next];
		header.CopyTo( block, 0 );
		for ( int i = 0; i < Position; i++ )
		{
			Instruction instruction = _instructions[i];
			if ( instruction.IsRemoved )
				continue;

			int target = instruction.Target < 0 ? UnusedRegister : places[instruction.Target];
			Span<uint> words = block.AsSpan( offsets[i], GetLength( instruction ) );
			words[0] = (uint)(instruction.Operation.Code | target << TargetShift | words.Length << LengthShift);
			for ( int j = 0; j < instruction.Inputs.Length; j++ )
				words[j + 1] = Encode( instruction.Inputs[j], places, constants );
			if ( instruction.Label is null )
				continue;

			block[labels] = (uint)offsets[instruction.Label.Position];
			words[instruction.Inputs.Length + 1] = FromHeap | (uint)labels++;
		}

		return block;
	}

	private static int GetLength( Instruction instruction )
		=> instruction.IsRemoved ? 0 : 1 + (instruction.Operation.IsWide ? InterpreterOperation.WideOperands : InterpreterOperation.SimpleOperands);

	private static uint Encode( in InterpreterOperand operand, int[] places, List<uint> constants )
	{
		uint word = operand.Place switch
		{
			OperandPlace.Constant => FromHeap | (uint)(constants.IndexOf( operand.Word ) + FirstConstant),
			OperandPlace.Address => FromHeap | (uint)(constants.IndexOf( (uint)places[operand.Register] ) + FirstConstant),
			OperandPlace.Heap => FromHeap | (uint)places[operand.Register] << BaseShift | operand.Word,
			_ => (uint)places[operand.Register],
		};
		if ( operand.IsNegated )
			word |= Negated;
		if ( operand.IsAbsolute )
			word |= Absolute;
		return word;
	}
}
