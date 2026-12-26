using System.Buffers.Binary;
using System.IO;

namespace Emulotl;

public sealed class RewindHistory
{
	public const int Capacity = 60;

	private const int PageSize = 4096;

	private readonly RewindPoint[] _points = new RewindPoint[Capacity];
	private readonly object _lock = new();
	private MemoryStream _newest = new();
	private MemoryStream _spare = new();
	private int _next;
	private int _count;

	public int Count
	{
		get
		{
			lock ( _lock )
				return _count;
		}
	}

	public RewindHistory()
	{
		for ( int i = 0; i < Capacity; i++ )
			_points[i] = new RewindPoint();
	}

	public RewindPoint this[int age] => _points[(_next - 1 - age + 2 * Capacity) % Capacity];

	public RewindPoint Capture( IEmulatorCore core )
	{
		lock ( _lock )
		{
			_spare.SetLength( 0 );
			core.SaveState( _spare, null );
			if ( _count > 0 )
				WriteChanges( this[0].Changes, _newest, _spare );

			(_newest, _spare) = (_spare, _newest);
			_next = (_next + 1) % Capacity;
			_count = Math.Min( _count + 1, Capacity );
			this[0].Picture = null;
			return this[0];
		}
	}

	public byte[] TakeBack( int age )
	{
		lock ( _lock )
		{
			for ( int i = 1; i <= age; i++ )
				Undo( _newest, this[i].Changes );

			_next = (_next - age + Capacity) % Capacity;
			_count -= age;
			return _newest.ToArray();
		}
	}

	public void Clear()
	{
		lock ( _lock )
			_count = 0;
	}

	private static void WriteChanges( MemoryStream changes, MemoryStream older, MemoryStream newer )
	{
		ReadOnlySpan<byte> before = older.GetBuffer().AsSpan( 0, (int)older.Length );
		ReadOnlySpan<byte> after = newer.GetBuffer().AsSpan( 0, (int)newer.Length );
		Span<byte> number = stackalloc byte[sizeof( int )];
		changes.SetLength( 0 );
		BinaryPrimitives.WriteInt32LittleEndian( number, before.Length );
		changes.Write( number );
		for ( int at = 0; at < before.Length; at += PageSize )
		{
			ReadOnlySpan<byte> page = before.Slice( at, Math.Min( PageSize, before.Length - at ) );
			if ( at + page.Length <= after.Length && page.SequenceEqual( after.Slice( at, page.Length ) ) )
				continue;

			BinaryPrimitives.WriteInt32LittleEndian( number, at );
			changes.Write( number );
			changes.Write( page );
		}
	}

	private static void Undo( MemoryStream state, MemoryStream changes )
	{
		ReadOnlySpan<byte> left = changes.GetBuffer().AsSpan( 0, (int)changes.Length );
		int length = BinaryPrimitives.ReadInt32LittleEndian( left );
		state.SetLength( length );
		for ( left = left[sizeof( int )..]; left.Length > 0; )
		{
			int at = BinaryPrimitives.ReadInt32LittleEndian( left );
			int size = Math.Min( PageSize, length - at );
			left.Slice( sizeof( int ), size ).CopyTo( state.GetBuffer().AsSpan( at ) );
			left = left[(sizeof( int ) + size)..];
		}
	}
}
