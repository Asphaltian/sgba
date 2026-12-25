namespace Emulotl.Switch;

public sealed class GpuChannelDevice : DriverDevice
{
	private const uint WaitFlag = 1;
	private const uint IncrementFlag = 1 << 1;
	private const uint IncrementByFlag = 1 << 8;
	private const int HeaderSize = 24;
	private const uint FenceSteps = 2;

	private const long CyclesPerSubmission = 100_000;
	private const long CyclesPerWord = 60;
	private const long CyclesPerCheck = 25_000;
	private const long LongestDelay = GpuQueue.FramesAhead * Kernel.CyclesPerFrame;

	private readonly Kernel _kernel;
	private readonly GpuQueue _queue;
	private readonly SyncPoints _points;
	private readonly Stack<GpuSubmission> _unused = new();
	private long _busyUntil;
	private readonly uint _point;
	private readonly KernelEvent[] _events;

	public GpuChannel Channel { get; }

	public GpuChannelDevice( Kernel kernel, SyncPoints points, GpuQueue queue, IGpuRenderer renderer )
	{
		_kernel = kernel;
		_queue = queue;
		_points = points;
		_point = points.Allocate();
		_events = [new KernelEvent( kernel ), new KernelEvent( kernel ), new KernelEvent( kernel )];
		Channel = new GpuChannel( renderer );
	}

	public override uint Control( uint request, Span<byte> data, ReadOnlySpan<byte> input, Span<byte> output )
	{
		switch ( request & 0xFFFF )
		{
			case 0x4801:
			case 0x4803:
			case 0x4809:
			case 0x480B:
			case 0x480C:
			case 0x480D:
			case 0x481D:
			case 0x4714:
			case 0x0007:
				return DriverResult.Success;
			case 0x4808:
				return Submit( data, data[HeaderSize..] );
			case 0x481B:
				return Submit( data, input );
			case 0x4818:
			case 0x481A:
				Write( data, 12, _point );
				Write( data, 16, _points.Get( _point ) );
				return DriverResult.Success;
			case 0x0002:
				Write( data, 4, _point );
				return DriverResult.Success;
			case 0x0003:
				Write( data, 4, 0 );
				return DriverResult.Success;
			default:
				return Unsupported( request );
		}
	}

	public override KernelEvent GetEvent( uint id ) => id is >= 1 and <= 3 ? _events[id - 1] : null;

	private uint Submit( Span<byte> data, ReadOnlySpan<byte> entries )
	{
		if ( Channel.Memory == null )
			return DriverResult.BadParameter;

		uint flags = Read( data, 12 );
		if ( (flags & (WaitFlag | IncrementByFlag)) == (WaitFlag | IncrementByFlag) )
			return DriverResult.BadParameter;

		uint steps = (flags & IncrementFlag) != 0 ? FenceSteps : 0;
		if ( (flags & IncrementByFlag) != 0 )
			steps += Read( data, 20 );
		uint threshold = _points.Reserve( _point, steps );

		if ( !_unused.TryPop( out GpuSubmission submission ) )
			submission = new GpuSubmission( Channel, Finish );
		submission.Clear();
		submission.Time = _kernel.Time;
		submission.FenceSteps = (flags & IncrementFlag) != 0 ? FenceSteps : 0;
		int count = (int)Read( data, 8 );
		for ( int i = 0; i < count && i * 8 + 8 <= entries.Length; i++ )
			submission.Add( ReadLong( entries, i * 8 ) );
		_queue.Enqueue( submission.Job );
		_busyUntil = Math.Max( _busyUntil, _kernel.Time ) + CyclesPerSubmission + submission.Words * CyclesPerWord;
		submission.Deadline = _busyUntil + LongestDelay;
		_kernel.Schedule( submission.Fence, _busyUntil - _kernel.Time );

		Write( data, 12, 0 );
		Write( data, 16, _point );
		Write( data, 20, threshold );
		return DriverResult.Success;
	}

	private void Finish( GpuSubmission submission )
	{
		if ( !_queue.TryWait( submission.Job, _kernel.Lead ) && _kernel.Time < submission.Deadline )
		{
			_kernel.Schedule( submission.Fence, CyclesPerCheck );
			return;
		}

		_queue.Wait( submission.Job );
		foreach ( uint point in submission.Reached )
			_points.Increment( point );
		for ( uint i = 0; i < submission.FenceSteps; i++ )
			_points.Increment( _point );
		_unused.Push( submission );
	}
}
