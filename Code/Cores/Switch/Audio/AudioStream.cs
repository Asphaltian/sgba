namespace Emulotl.Switch;

public readonly record struct AudioBuffer( ulong Tag, ulong Address, int Size );

public sealed class AudioStream( Kernel kernel, int channels ) : IAudioSource
{
	public const int MaximumBuffers = 32;

	private readonly Queue<AudioBuffer> _pending = new();
	private readonly Queue<ulong> _released = new();
	private int _position;

	public KernelEvent Released { get; } = new( kernel );
	public bool IsStarted { get; set; }
	public float Volume { get; set; } = 1f;
	public ulong PlayedSamples { get; private set; }
	public int PendingCount => _pending.Count;

	public bool Contains( ulong tag )
	{
		foreach ( AudioBuffer buffer in _pending )
		{
			if ( buffer.Tag == tag )
				return true;
		}

		return false;
	}

	public void Append( AudioBuffer buffer ) => _pending.Enqueue( buffer );

	public bool TryRelease( out ulong tag ) => _released.TryDequeue( out tag );

	public bool Flush()
	{
		if ( _pending.Count == 0 )
			return false;

		while ( _pending.TryDequeue( out AudioBuffer buffer ) )
			_released.Enqueue( buffer.Tag );
		_position = 0;
		Released.Signal();
		return true;
	}

	public void Mix( Span<int> target )
	{
		if ( !IsStarted )
			return;

		int stride = channels * sizeof( short );
		bool hasReleased = false;
		int at = 0;
		while ( at < target.Length && _pending.TryPeek( out AudioBuffer buffer ) )
		{
			if ( _position + stride > buffer.Size )
			{
				_released.Enqueue( _pending.Dequeue().Tag );
				_position = 0;
				hasReleased = true;
				continue;
			}

			ulong address = buffer.Address + (ulong)_position;
			target[at++] += Read( address, 0 );
			target[at++] += Read( address, 1 );
			_position += stride;
			PlayedSamples++;
		}

		if ( hasReleased )
			Released.Signal();
	}

	private int Read( ulong address, int side )
	{
		if ( channels == 1 )
			return Scale( Sample( address, 0 ) );
		if ( channels == 2 )
			return Scale( Sample( address, side ) );

		const float SideGain = 0.707f;
		float mixed = Sample( address, side ) + SideGain * (Sample( address, 2 ) + Sample( address, 4 + side ));
		return Scale( mixed );
	}

	private short Sample( ulong address, int channel ) => (short)kernel.Memory.Read16( address + (ulong)channel * sizeof( short ) );

	private int Scale( float sample ) => (int)(sample * Volume);
}
