using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;

namespace Emulotl;

public sealed partial class EmulatorComponent
{
	private readonly struct FramePacket( short[] audio, int audioSamples, byte[] saveData, RewindPoint rewindPoint )
	{
		public readonly short[] Audio = audio;
		public readonly int AudioSamples = audioSamples;
		public readonly byte[] SaveData = saveData;
		public readonly RewindPoint RewindPoint = rewindPoint;
	}

	private enum EmulatorCoreThreadState
	{
		Initialized = -1,
		Running = 0,
		Request,
		Interrupted,
		Paused,
		Crashed,
		Interrupting,
		Exiting,
		Shutdown
	}

	[Flags]
	private enum EmulatorCoreThreadRequest
	{
		None = 0,
		Pause = 1,
		Wait = 2,
		Reset = 4,
		RunOn = 8,
		Crashed = 16
	}

	private sealed class EmulatorCoreThread
	{
		public IEmulatorCore Core { get; }
		public EmulatorCoreSync Sync { get; } = new();
		public ConcurrentQueue<FramePacket> PostedFrames { get; } = new();
		public RewindHistory Rewind { get; }

		private readonly ConcurrentQueue<Action<IEmulatorCore>> _runQueue = new();
		private readonly SemaphoreSlim _stateOnThreadSignal = new( 0, 1 );
		private readonly object _stateLock = new();
		private readonly object _motionLock = new();
		private readonly SemaphoreSlim _coreGate;
		private readonly Func<ushort> _readInputKeysActive;
		private readonly Func<long> _readSticks;
		private readonly Func<int> _readTouchState;
		private readonly Action<string> _logError;
		private readonly Action _resetCallback;
		private readonly short[][] _audioBuffers;
		private CancellationTokenSource _cts;
		private EmulatorCoreThreadState _state = EmulatorCoreThreadState.Initialized;
		private EmulatorCoreThreadRequest _requested;
		private MotionState _motion;
		private int _audioBufferIndex;
		private int _framesToRewindPoint;
		private bool _waitPrologueActive;
		private bool _waitPrologueVideoFrameWait;
		private bool _waitPrologueAudioWait;

		public EmulatorCoreThread(
			IEmulatorCore core,
			SemaphoreSlim coreGate,
			Func<ushort> readInputKeysActive,
			Func<long> readSticks,
			Func<int> readTouchState,
			Action<string> logError,
			Action resetCallback )
		{
			Core = core;
			if ( core.Profile.StateSlotCount > 0 )
				Rewind = new RewindHistory();
			_coreGate = coreGate;
			_readInputKeysActive = readInputKeysActive;
			_readSticks = readSticks;
			_readTouchState = readTouchState;
			_logError = logError;
			_resetCallback = resetCallback;
			_audioBuffers = new short[4][];

			int audioBufferSize = core.Profile.AudioSamplesPerFrame * core.Profile.AudioChannels;
			for ( int i = 0; i < _audioBuffers.Length; i++ )
				_audioBuffers[i] = new short[audioBufferSize];

			if ( core.MainThread != null )
				core.MainThread.Queued = Sync.ForceFrame;
		}

		public Exception Failure { get; private set; }
		public bool HasCrashed => IsRequested( EmulatorCoreThreadRequest.Crashed );

		public void SetMotion( MotionState motion )
		{
			lock ( _motionLock )
				_motion = motion;
		}

		public void Start()
		{
			if ( _cts != null )
				return;

			_cts = new CancellationTokenSource();
			ChangeState( EmulatorCoreThreadState.Running );
			_ = GameTask.RunInThreadAsync( Run );
		}

		public void End()
		{
			ChangeState( EmulatorCoreThreadState.Exiting );
			_cts?.Cancel();
			Sync.SetAudioSync( false );
			Sync.SetVideoSync( false );
			Sync.ForceFrame();
			_stateOnThreadSignal.Signal();
			_cts = null;
		}

		public void Reset()
		{
			SendRequest( EmulatorCoreThreadRequest.Reset );
			_stateOnThreadSignal.Signal();
			Sync.ForceFrame();
		}

		public void Pause()
		{
			SendRequest( EmulatorCoreThreadRequest.Pause );
			WaitPrologue();
			_stateOnThreadSignal.Signal();
			Sync.ForceFrame();
		}

		public void Unpause()
		{
			CancelRequest( EmulatorCoreThreadRequest.Pause );
			WaitEpilogue();
			_stateOnThreadSignal.Signal();
			Sync.ForceFrame();
		}

		public void SetPaused( bool paused )
		{
			if ( paused )
				Pause();
			else
				Unpause();
		}

		public void RunFunction( Action<IEmulatorCore> run )
		{
			if ( run == null || _cts == null )
				return;

			_runQueue.Enqueue( run );
			SendRequest( EmulatorCoreThreadRequest.RunOn );
			_stateOnThreadSignal.Signal();
			Sync.ForceFrame();
		}

		private async Task Run()
		{
			CancellationTokenSource cts = _cts;
			if ( cts == null )
				return;

			CancellationToken token = cts.Token;

			try
			{
				while ( !token.IsCancellationRequested )
				{
					EmulatorCoreThreadRequest pendingRequests = TakePendingRequests();
					RunPendingRequests( pendingRequests );

					if ( IsRequested( EmulatorCoreThreadRequest.Pause | EmulatorCoreThreadRequest.Wait | EmulatorCoreThreadRequest.Crashed ) )
					{
						ChangeState( EmulatorCoreThreadState.Paused );
						await _stateOnThreadSignal.WaitAsync( SyncWaitMilliseconds, token );
						continue;
					}

					ChangeState( EmulatorCoreThreadState.Running );
					FramePacket frame = RunFrame( token );
					PostedFrames.Enqueue( frame );
					await Sync.ProduceAudioAsync( frame.AudioSamples, token );
					await Sync.PostFrameAsync( token );
					await GameTask.Yield();
				}

				ChangeState( EmulatorCoreThreadState.Shutdown );
			}
			catch ( OperationCanceledException )
			{
				ChangeState( EmulatorCoreThreadState.Shutdown );
			}
			catch ( Exception ex )
			{
				Failure = ex;
				SendRequest( EmulatorCoreThreadRequest.Crashed );
				ChangeState( EmulatorCoreThreadState.Crashed );
				_logError?.Invoke( $"Emulation worker error: {ex.Message}\n{ex.StackTrace}" );
			}
		}

		private FramePacket RunFrame( CancellationToken token )
		{
			short[] audio;
			int audioSamples;
			byte[] saveData = null;
			RewindPoint rewindPoint;

			_coreGate.Wait();
			try
			{
				Core.SetButtons( 0, _readInputKeysActive() );

				long sticks = _readSticks();
				Core.SetSticks( StickState.UnpackLeft( sticks ), StickState.UnpackRight( sticks ) );

				TouchState.Apply( Core, _readTouchState() );

				lock ( _motionLock )
					Core.SetMotion( _motion );

				Core.RunFrame();

				if ( token.IsCancellationRequested )
					return default;

				int bufferIndex = _audioBufferIndex;
				_audioBufferIndex = (bufferIndex + 1) & 3;
				audio = _audioBuffers[bufferIndex];

				audioSamples = Core.Audio.SamplesWritten;
				if ( audioSamples > 0 )
					Buffer.BlockCopy( Core.Audio.OutputBuffer, 0, audio, 0, audioSamples * Core.Profile.AudioChannels * sizeof( short ) );

				if ( Core.SaveData is { } save && save.ConsumeDirty() && save.Data.Length > 0 )
					saveData = [.. save.Data];

				rewindPoint = CaptureRewindPoint();
			}
			finally
			{
				_coreGate.Release();
			}

			return new FramePacket( audio, audioSamples, saveData, rewindPoint );
		}

		private RewindPoint CaptureRewindPoint()
		{
			if ( Rewind == null || --_framesToRewindPoint > 0 )
				return null;

			_framesToRewindPoint = (int)Math.Round( Core.Profile.NativeFps );
			return Rewind.Capture( Core );
		}

		private EmulatorCoreThreadRequest TakePendingRequests()
		{
			lock ( _stateLock )
			{
				EmulatorCoreThreadRequest pendingRequests = _requested;
				_requested &= EmulatorCoreThreadRequest.Pause | EmulatorCoreThreadRequest.Wait | EmulatorCoreThreadRequest.Crashed;
				return pendingRequests;
			}
		}

		private void RunPendingRequests( EmulatorCoreThreadRequest pendingRequests )
		{
			if ( (pendingRequests & EmulatorCoreThreadRequest.Reset) != 0 )
			{
				_coreGate.Wait();
				try
				{
					Core.Reset();
					Rewind?.Clear();
				}
				finally { _coreGate.Release(); }
				_resetCallback?.Invoke();
			}

			if ( (pendingRequests & EmulatorCoreThreadRequest.RunOn) != 0 )
				RunPendingFunctions();
		}

		private void RunPendingFunctions()
		{
			while ( _runQueue.TryDequeue( out Action<IEmulatorCore> run ) )
			{
				try
				{
					_coreGate.Wait();
					try { run( Core ); }
					finally { _coreGate.Release(); }
				}
				catch ( Exception ex )
				{
					EmuLog.Write( LogCategory.Core, LogLevel.Error, ex.Message );
				}
			}
		}

		private void WaitPrologue()
		{
			if ( _waitPrologueActive )
				return;

			Sync.WaitPrologue( out _waitPrologueVideoFrameWait, out _waitPrologueAudioWait );
			_waitPrologueActive = true;
		}

		private void WaitEpilogue()
		{
			if ( !_waitPrologueActive )
				return;

			Sync.WaitEpilogue( _waitPrologueVideoFrameWait, _waitPrologueAudioWait );
			_waitPrologueActive = false;
		}

		private bool IsRequested( EmulatorCoreThreadRequest request )
		{
			lock ( _stateLock )
			{
				return (_requested & request) != 0;
			}
		}

		private void SendRequest( EmulatorCoreThreadRequest request )
		{
			lock ( _stateLock )
			{
				_requested |= request;
				if ( _state is EmulatorCoreThreadState.Running or EmulatorCoreThreadState.Paused or EmulatorCoreThreadState.Crashed )
					_state = EmulatorCoreThreadState.Request;
			}
		}

		private void CancelRequest( EmulatorCoreThreadRequest request )
		{
			lock ( _stateLock )
			{
				_requested &= ~request;
				if ( _state == EmulatorCoreThreadState.Request && _requested == EmulatorCoreThreadRequest.None )
					_state = EmulatorCoreThreadState.Running;
			}
		}

		private void ChangeState( EmulatorCoreThreadState state )
		{
			lock ( _stateLock )
			{
				_state = state;
			}
		}
	}
}
