using System.Threading.Tasks;

namespace Emulotl.Switch;

public sealed class StorageReader( Kernel kernel )
{
	private const ulong SmallSize = 1 << 16;
	private const ulong ChunkSize = 1 << 20;

	private readonly Dictionary<GuestThread, PendingRead> _pending = new();
	private readonly SafePoint _safePoint = kernel.Memory.SafePoints[Kernel.ReaderThread];
	private readonly object _lock = new();
	private bool _isStopped;

	public uint Read( IpcCall call, IFileContent file, long offset, ulong address, ulong size )
	{
		size = Math.Min( size, (ulong)(file.Length - offset) );
		if ( size < SmallSize )
		{
			FileTransfer.Read( file, offset, kernel.Memory, address, size );
			return KernelResult.Success;
		}

		if ( _pending.Remove( call.Thread, out PendingRead read ) )
		{
			read.Work.GetAwaiter().GetResult();
			return KernelResult.Success;
		}

		_pending[call.Thread] = read = new PendingRead( kernel, GameTask.RunInThreadAsync( () => Run( file, offset, address, size ) ) );
		return call.Wait( read.Finished );
	}

	public void Stop()
	{
		lock ( _lock )
			_isStopped = true;
	}

	private void Run( IFileContent file, long offset, ulong address, ulong size )
	{
		for ( ulong at = 0; at < size; at += ChunkSize )
		{
			lock ( _lock )
			{
				if ( _isStopped )
					return;

				_safePoint.LeaveSafeRegion();
				try
				{
					FileTransfer.Read( file, offset + (long)at, kernel.Memory, address + at, Math.Min( size - at, ChunkSize ) );
				}
				finally
				{
					_safePoint.EnterSafeRegion();
				}
			}
		}
	}

	private sealed class PendingRead
	{
		private const long CyclesPerCheck = 25_000;

		private readonly Kernel _kernel;
		private readonly KernelTimer _check;

		public Task Work { get; }
		public KernelEvent Finished { get; }

		public PendingRead( Kernel kernel, Task work )
		{
			_kernel = kernel;
			_check = new KernelTimer( Check );
			Work = work;
			Finished = new KernelEvent( kernel );
			kernel.Schedule( _check, CyclesPerCheck );
		}

		private void Check()
		{
			while ( !Work.IsCompleted && _kernel.Lead > 0 ) { }
			if ( Work.IsCompleted )
				Finished.Signal();
			else
				_kernel.Schedule( _check, CyclesPerCheck );
		}
	}
}
