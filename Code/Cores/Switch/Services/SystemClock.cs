namespace Emulotl.Switch;

public sealed class SystemClock
{
	public const int PointSize = 24;
	public const int ContextSize = 32;

	private const int SharedSize = 0x1000;
	private const int SteadyOffset = 0x00;
	private const int LocalOffset = 0x38;
	private const int NetworkOffset = 0x80;
	private const int CorrectionOffset = 0xC8;
	private const int AdjustmentOffset = 0xD0;
	private const int AdjustmentFactorOffset = AdjustmentOffset + 16;
	private const int AdjustmentSourceOffset = AdjustmentOffset + 48;

	private readonly Kernel _kernel;
	private readonly long _start;

	public SharedMemory Shared { get; }
	public Guid Source { get; } = Guid.NewGuid();
	public TimeSpan Offset { get; }

	public string ZoneName => Offset == TimeSpan.Zero ? "UTC" : $"{(Offset < TimeSpan.Zero ? '-' : '+')}{Offset:hhmm}";
	public long SteadySeconds => _kernel.Time / Kernel.CyclesPerSecond;
	public long Now => _start + SteadySeconds;

	public SystemClock( Kernel kernel, DateTimeOffset start )
	{
		_kernel = kernel;
		_start = start.ToUnixTimeSeconds();
		Offset = start.Offset;
		Shared = new SharedMemory( kernel.Space, SharedSize );
		Span<byte> memory = kernel.Memory.GetPages( Shared.Offset, SharedSize );
		Source.TryWriteBytes( memory.Slice( SteadyOffset + 16, 16 ) );
		WriteContext( memory.Slice( LocalOffset + 8, ContextSize ) );
		WriteContext( memory.Slice( NetworkOffset + 8, ContextSize ) );
		memory[CorrectionOffset + 4] = 1;
		memory[AdjustmentFactorOffset] = 1;
		Source.TryWriteBytes( memory.Slice( AdjustmentSourceOffset, 16 ) );
	}

	public void WriteContext( Span<byte> target )
	{
		target[..ContextSize].Clear();
		BitConverter.TryWriteBytes( target, _start );
		Source.TryWriteBytes( target.Slice( ContextSize - 16, 16 ) );
	}

	public void WritePoint( Span<byte> target )
	{
		BitConverter.TryWriteBytes( target, SteadySeconds );
		Source.TryWriteBytes( target.Slice( PointSize - 16, 16 ) );
	}
}
