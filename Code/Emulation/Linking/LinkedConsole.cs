using System.Collections.Concurrent;
using System.Threading;

namespace Emulotl;

public sealed class LinkedConsole
{
	private const int MaxQueuedFrames = 4;
	private const int FrameCreditMax = 2;
	private const int StateIntervalFrames = 30;

	public IEmulatorCore Core { get; }
	public int Slot { get; }

	public bool IsLocal => Slot == 0;
	public long FrameCount => Interlocked.Read( ref _frameCount );
	public long UploadedFrame { get; set; } = -1;
	public bool HasUploadedFrame { get; set; }
	public bool IsMicrophoneOpen { get; set; }
	public ScreenStreamer Streamer { get; init; }
	public StateEncoder StateEncoder { get; } = new();

	internal CancellationTokenSource Cancellation { get; set; }
	internal bool UsedMainThread { get; set; }

	private readonly SemaphoreSlim _gate = new( 1, 1 );
	private readonly SemaphoreSlim _wake = new( 0, 1 );
	private readonly SemaphoreSlim _frameCredit = new( 0, FrameCreditMax );
	private readonly ConcurrentQueue<LinkAvPacket> _frames = new();
	private byte[] _latestState;
	private int _buttons;
	private int _touch;
	private long _frameCount;
	private bool _midFrame;

	public LinkedConsole( IEmulatorCore core, int slot )
	{
		Core = core;
		Slot = slot;
	}

	public void SetInput( int buttons, int touch )
	{
		Interlocked.Exchange( ref _buttons, buttons );
		Interlocked.Exchange( ref _touch, touch );
	}

	public void Enter()
	{
		while ( !_gate.Wait( 1 ) )
			Core.MainThread?.RunPending();
	}

	public void Exit() => _gate.Release();

	public bool TryDequeueFrame( out LinkAvPacket frame ) => _frames.TryDequeue( out frame );

	public byte[] TakeState() => Interlocked.Exchange( ref _latestState, null );

	public void Wake() => Signal( _wake );

	internal void WaitForWake( int milliseconds ) => _wake.Wait( milliseconds );

	internal void GrantFrame() => Signal( _frameCredit );

	internal bool TakeFrameCredit( int milliseconds, CancellationToken token ) =>
		_midFrame || _frameCredit.Wait( milliseconds, token );

	internal void Step( CancellationToken token )
	{
		_gate.Wait( token );
		try
		{
			if ( !_midFrame )
			{
				Core.SetButtons( 0, (ulong)Interlocked.CompareExchange( ref _buttons, 0, 0 ) );
				TouchState.Apply( Core, Interlocked.CompareExchange( ref _touch, 0, 0 ) );
			}

			_midFrame = !Core.StepFrame();
			if ( !_midFrame )
				FinishFrame();
		}
		finally
		{
			_gate.Release();
		}
	}

	private void FinishFrame()
	{
		long frame = Interlocked.Increment( ref _frameCount );

		int samples = Core.Audio.SamplesWritten;
		short[] audio = null;
		if ( samples > 0 )
			audio = Core.Audio.OutputBuffer.AsSpan( 0, samples * Core.Profile.AudioChannels ).ToArray();

		byte[] saveData = null;
		if ( Core.SaveData.ConsumeDirty() && Core.SaveData.Data.Length > 0 )
			saveData = [.. Core.SaveData.Data];

		_frames.Enqueue( new LinkAvPacket { Audio = audio, SaveData = saveData, Rumble = Core.Rumble } );
		while ( _frames.Count > MaxQueuedFrames && _frames.TryDequeue( out _ ) ) { }

		if ( !IsLocal && frame % StateIntervalFrames == 0 )
			Interlocked.Exchange( ref _latestState, Core.SaveState( null ) );
	}

	private static void Signal( SemaphoreSlim semaphore )
	{
		try { semaphore.Release(); }
		catch ( SemaphoreFullException ) { }
	}
}
