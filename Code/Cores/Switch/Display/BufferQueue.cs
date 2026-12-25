using System.Buffers.Binary;

namespace Emulotl.Switch;

public enum BufferState
{
	Free,
	Dequeued,
	Queued,
	Acquired,
}

public sealed class BufferSlot
{
	public GraphicBuffer Buffer;
	public BufferState State;
	public long Frame;
	public PictureArea Area;
	public int SwapInterval;
	public byte[] Fence;
}

public sealed class BufferQueue
{
	private const int SlotCount = 64;
	private const int FenceSize = 0x24;
	private const int WouldBlock = -11;
	private const int NoInit = -19;
	private const int BadValue = -22;
	private const int InvalidOperation = -37;

	private readonly BufferSlot[] _slots = new BufferSlot[SlotCount];
	private readonly Queue<BufferSlot> _queue = new();
	private readonly byte[] _noFence = new byte[FenceSize];
	private BufferSlot _shown;
	private int _width = Display.Width;
	private int _height = Display.Height;
	private int _format = 1;
	private int _connected;
	private long _frame;
	private long _shownAt;

	public KernelEvent FreeSlot { get; }

	public BufferQueue( Kernel kernel )
	{
		FreeSlot = new KernelEvent( kernel );
		for ( int i = 0; i < SlotCount; i++ )
			_slots[i] = new BufferSlot();
	}

	public bool Transact( uint code, ref ParcelReader input, ParcelWriter output )
	{
		switch ( code )
		{
			case 1:
				Request( input.ReadInt32(), output );
				return true;
			case 2:
				input.ReadInt32();
				output.Write( 0 );
				return true;
			case 3:
				return Dequeue( ref input, output );
			case 4:
				output.Write( Detach( input.ReadInt32() ) );
				return true;
			case 7:
				Enqueue( ref input, output );
				return true;
			case 8:
				Cancel( input.ReadInt32() );
				output.Write( 0 );
				return true;
			case 9:
				Query( input.ReadInt32(), output );
				return true;
			case 10:
				input.ReadInt32();
				Connect( input.ReadInt32(), output );
				return true;
			case 11:
				output.Write( Disconnect( input.ReadInt32() ) );
				return true;
			case 14:
				Set( ref input );
				output.Write( 0 );
				return true;
			default:
				EmuLog.Write( LogCategory.Video, LogLevel.Stub, $"Buffer queue has no transaction {code}" );
				output.Write( InvalidOperation );
				return true;
		}
	}

	private void Request( int index, ParcelWriter output )
	{
		GraphicBuffer buffer = index is >= 0 and < SlotCount ? _slots[index].Buffer : null;
		output.Write( buffer != null ? 1 : 0 );
		if ( buffer != null )
			output.WriteObject( buffer.Data );
		output.Write( buffer != null ? 0 : BadValue );
	}

	private bool Dequeue( ref ParcelReader input, ParcelWriter output )
	{
		bool isAsync = input.ReadBool();
		int width = input.ReadInt32();
		int height = input.ReadInt32();
		int index = FindFree();
		if ( index < 0 && !isAsync )
			return false;

		int status = 0;
		if ( index < 0 )
			status = WouldBlock;
		else if ( width != 0 && (_slots[index].Buffer.Width != width || _slots[index].Buffer.Height != height) )
			status = NoInit;

		output.Write( status == 0 ? index : -1 );
		output.Write( 1 );
		output.WriteObject( status == 0 && _slots[index].Fence != null ? _slots[index].Fence : _noFence );
		output.Write( status );
		if ( status == 0 )
			_slots[index].State = BufferState.Dequeued;
		UpdateFreeSlot();
		return true;
	}

	private int FindFree()
	{
		int best = -1;
		for ( int i = 0; i < SlotCount; i++ )
		{
			BufferSlot slot = _slots[i];
			if ( slot.Buffer != null && slot.State == BufferState.Free && (best < 0 || slot.Frame < _slots[best].Frame) )
				best = i;
		}

		return best;
	}

	private int Detach( int index )
	{
		if ( index is < 0 or >= SlotCount || _slots[index].State != BufferState.Dequeued )
			return BadValue;

		_slots[index].Buffer = null;
		_slots[index].State = BufferState.Free;
		return 0;
	}

	private void Enqueue( ref ParcelReader input, ParcelWriter output )
	{
		int index = input.ReadInt32();
		ReadOnlySpan<byte> details = input.ReadObject();
		int status = BadValue;
		if ( index is >= 0 and < SlotCount && _slots[index].State == BufferState.Dequeued )
		{
			BufferSlot slot = _slots[index];
			slot.State = BufferState.Queued;
			slot.Frame = ++_frame;
			slot.Area = new PictureArea(
				BinaryPrimitives.ReadInt32LittleEndian( details[12..] ),
				BinaryPrimitives.ReadInt32LittleEndian( details[16..] ),
				BinaryPrimitives.ReadInt32LittleEndian( details[20..] ),
				BinaryPrimitives.ReadInt32LittleEndian( details[24..] ),
				BinaryPrimitives.ReadInt32LittleEndian( details[32..] ) );
			slot.SwapInterval = BinaryPrimitives.ReadInt32LittleEndian( details[44..] );
			slot.Fence ??= new byte[FenceSize];
			details.Slice( 48, FenceSize ).CopyTo( slot.Fence );
			_queue.Enqueue( slot );
			status = 0;
		}

		WriteState( output );
		output.Write( status );
	}

	private void Cancel( int index )
	{
		if ( index is < 0 or >= SlotCount || _slots[index].State != BufferState.Dequeued )
			return;

		_slots[index].State = BufferState.Free;
		UpdateFreeSlot();
	}

	private void Query( int what, ParcelWriter output )
	{
		int? value = what switch
		{
			0 => _width,
			1 => _height,
			2 => _format,
			3 => 1,
			9 => _queue.Count > 1 ? 1 : 0,
			10 => 0,
			12 => SlotCount,
			_ => null,
		};
		output.Write( value ?? 0 );
		output.Write( value == null ? BadValue : 0 );
	}

	private void Connect( int api, ParcelWriter output )
	{
		bool isFree = _connected == 0;
		if ( isFree )
			_connected = api;
		WriteState( output );
		output.Write( isFree ? 0 : BadValue );
	}

	private int Disconnect( int api )
	{
		if ( _connected != api )
			return BadValue;

		_connected = 0;
		_queue.Clear();
		_shown = null;
		foreach ( BufferSlot slot in _slots )
		{
			slot.Buffer = null;
			slot.State = BufferState.Free;
			slot.Fence = null;
		}

		FreeSlot.Signal();
		return 0;
	}

	private void Set( ref ParcelReader input )
	{
		BufferSlot slot = _slots[input.ReadInt32()];
		slot.Buffer = input.ReadBool() ? new GraphicBuffer( input.ReadObject() ) : null;
		slot.State = BufferState.Free;
		slot.Frame = 0;
		slot.Fence = null;
		if ( slot.Buffer != null )
		{
			_width = slot.Buffer.Width;
			_height = slot.Buffer.Height;
			_format = slot.Buffer.Format;
		}

		UpdateFreeSlot();
	}

	private void WriteState( ParcelWriter output )
	{
		output.Write( _width );
		output.Write( _height );
		output.Write( 0 );
		output.Write( _queue.Count );
	}

	private void UpdateFreeSlot()
	{
		if ( FindFree() >= 0 )
			FreeSlot.Signal();
		else
			FreeSlot.Clear();
	}

	public BufferSlot Acquire( long time )
	{
		if ( _queue.Count == 0 || _shown != null && time - _shownAt < _shown.SwapInterval )
		{
			ReleaseOnly();
			return null;
		}

		BufferSlot next = _queue.Dequeue();
		if ( _shown != null && _shown != next && _shown.State == BufferState.Acquired )
			_shown.State = BufferState.Free;
		next.State = BufferState.Acquired;
		_shown = next;
		_shownAt = time;
		UpdateFreeSlot();
		return next;
	}

	private void ReleaseOnly()
	{
		int count = 0;
		foreach ( BufferSlot slot in _slots )
		{
			if ( slot.Buffer != null )
				count++;
		}

		if ( count != 1 || _shown?.State != BufferState.Acquired )
			return;

		_shown.State = BufferState.Free;
		UpdateFreeSlot();
	}
}
