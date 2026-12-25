namespace Emulotl.Switch;

public sealed class QueuedSpace( GpuMemory memory, GpuQueue queue )
{
	private readonly Queue<SpaceChange> _changes = new();

	public GpuMemory Memory => memory;

	public void Map( ulong address, ulong source, ulong size, byte kind ) => Change( address, source, size, kind, true );

	public void Unmap( ulong address, ulong size ) => Change( address, 0, size, 0, false );

	private void Change( ulong address, ulong source, ulong size, byte kind, bool isMapped )
	{
		SpaceChange change = _changes.TryPeek( out SpaceChange oldest ) && oldest.Job.IsDone ? _changes.Dequeue() : new SpaceChange( memory );
		change.Set( address, source, size, kind, isMapped );
		_changes.Enqueue( change );
		queue.Enqueue( change.Job );
	}
}
