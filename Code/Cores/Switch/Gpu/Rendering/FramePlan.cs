using System.Threading.Tasks;

namespace Emulotl.Switch;

public enum PlanStepKind : byte
{
	Draw,
	ClearColor,
	Sample,
	Copy,
	CopySlice,
	BindImage,
	CopyWords,
	PatchWords,
	CountInstances,
	CopyEach,
	Dispatch,
	Present,
}

public struct PlanStep
{
	public PlanStepKind Kind;
	public bool AreLines;
	public bool IsEncoded;
	public Pipeline Pipeline;
	public Pipeline Interpreter;
	public RenderSurface Color;
	public RenderSurface Depth;
	public HostImage Source;
	public HostImage Target;
	public int Level;
	public int Layer;
	public int First;
	public int Place;
	public int Count;
	public Vector3Int Threads;
	public Vector4 Value;
}

public readonly record struct ImagePatch( int At, HostImage Image, bool IsEncoded );

public readonly record struct SamplerPatch( int At, SamplerImage Sampler );

public readonly record struct ImageCreation( HostImage Image, Task Task );

public readonly record struct HeapCopy( int Source, int Count, int Target );

public sealed class FramePlan( int start )
{
	public const int Capacity = 4 << 20;
	public const int ArgumentWords = 5;
	public const int InstanceCountWord = 1;

	private readonly uint[] _arguments = new uint[ArgumentLimit * ArgumentWords];
	private PlanStep[] _steps = new PlanStep[StepCount];
	private int _stepCount;

	private const int ArgumentLimit = 1 << 15;
	private const int StepCount = 4096;
	private const int ArgumentSpace = (ArgumentLimit + 1) * ArgumentWords;

	public const int Space = Capacity - ArgumentSpace;

	public readonly uint[] Words = new uint[Capacity];

	public int Start => start;
	public int Count { get; private set; }
	public int ArgumentCount { get; private set; }
	public int FirstArgument { get; private set; }
	public int SampleSlots { get; set; }
	public long Number { get; set; }
	public long Frame { get; set; }
	public ReadOnlySpan<PlanStep> Steps => _steps.AsSpan( 0, _stepCount );
	public List<ImagePatch> Images { get; } = new();
	public List<SamplerPatch> Samplers { get; } = new();
	public List<ImageCreation> Creations { get; } = new();
	public List<HeapCopy> Copies { get; } = new();
	public List<HostImage> Retired { get; } = new();
	public List<SurfaceRead> Reads { get; } = new();
	public List<SampleTest> Tests { get; } = new();

	public bool IsEmpty => _stepCount == 0 && Copies.Count == 0 && Creations.Count == 0 && Retired.Count == 0;

	public void Clear()
	{
		Count = 0;
		ArgumentCount = 0;
		SampleSlots = 0;
		_stepCount = 0;
		Images.Clear();
		Samplers.Clear();
		Creations.Clear();
		Copies.Clear();
		Retired.Clear();
		Reads.Clear();
		Tests.Clear();
	}

	public void Create( HostImage image, Action create ) => Creations.Add( new ImageCreation( image, GameTask.RunInThreadAsync( create ) ) );

	public ref PlanStep AddStep( PlanStepKind kind )
	{
		if ( _stepCount == _steps.Length )
			Array.Resize( ref _steps, _steps.Length * 2 );

		ref PlanStep step = ref _steps[_stepCount++];
		step = default;
		step.Kind = kind;
		return ref step;
	}

	public void WithdrawInterpreter( ulong program )
	{
		foreach ( ref PlanStep step in _steps.AsSpan( 0, _stepCount ) )
		{
			if ( step.Pipeline?.Program.Hash != program )
				continue;

			step.Interpreter = null;
			step.Pipeline.Program.IsAwaited = true;
		}
	}

	public void AddSteps( List<PlanStep> steps )
	{
		foreach ( PlanStep step in steps )
			AddStep( step.Kind ) = step;
	}

	public bool HasSpace( int words, int arguments = 1 ) => Count + words <= Space && ArgumentCount + arguments <= ArgumentLimit;

	public int Reserve( int words )
	{
		int at = Count;
		Count += words;
		return at;
	}

	public void Trim( int count ) => Count = count;

	public int AddArguments( uint indexCount, uint instanceCount, uint firstIndex, uint record )
	{
		Span<uint> target = _arguments.AsSpan( ArgumentCount * ArgumentWords, ArgumentWords );
		target[0] = indexCount;
		target[1] = instanceCount;
		target[2] = firstIndex;
		target[3] = 0;
		target[4] = record;
		return ArgumentCount++;
	}

	public int RepeatArguments( int first, uint flags )
	{
		Span<uint> target = _arguments.AsSpan( ArgumentCount * ArgumentWords, ArgumentWords );
		_arguments.AsSpan( first * ArgumentWords, ArgumentWords ).CopyTo( target );
		target[^1] |= flags;
		return ArgumentCount++;
	}

	public void Finish()
	{
		FirstArgument = (start + Count + ArgumentWords - 1) / ArgumentWords;
		int at = FirstArgument * ArgumentWords - start;
		_arguments.AsSpan( 0, ArgumentCount * ArgumentWords ).CopyTo( Words.AsSpan( at ) );
		Count = at + ArgumentCount * ArgumentWords;
	}
}
