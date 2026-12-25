using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

namespace Emulotl;

public sealed partial class EmulatorComponent
{
	private sealed class EmulatorCoreSync
	{
		public int VideoFramePending { get; private set; }
		public bool VideoFrameWait { get; private set; }
		public bool AudioWait { get; private set; }
		public int AudioHighWater { get; set; }
		public int FramesAhead { get; private set; } = 1;

		private readonly object _videoFrameLock = new();
		private readonly object _audioBufferLock = new();
		private readonly SemaphoreSlim _videoFrameAvailable = new( 0, 1 );
		private readonly SemaphoreSlim _videoFrameRequired = new( 0, 1 );
		private readonly SemaphoreSlim _audioRequired = new( 0, 1 );
		private int _audioSamplesPending;

		public void LoadCoreOptions( bool audioSync, bool videoSync, int framesAhead )
		{
			AudioWait = audioSync;
			VideoFrameWait = videoSync;
			FramesAhead = framesAhead;
			AudioHighWater = 512;
		}

		public async Task PostFrameAsync( CancellationToken token )
		{
			lock ( _videoFrameLock )
			{
				VideoFramePending++;
				_videoFrameAvailable.Signal();
			}

			while ( true )
			{
				lock ( _videoFrameLock )
				{
					if ( !VideoFrameWait || VideoFramePending < FramesAhead )
						return;
				}

				await _videoFrameRequired.WaitAsync( SyncWaitMilliseconds, token );
			}
		}

		public void ForceFrame()
		{
			_videoFrameAvailable.Signal();
			_videoFrameRequired.Signal();
		}

		public void WaitPrologue( out bool videoFrameWait, out bool audioWait )
		{
			lock ( _videoFrameLock )
			{
				videoFrameWait = VideoFrameWait;
				VideoFrameWait = false;
				_videoFrameAvailable.Signal();
				_videoFrameRequired.Signal();
			}

			lock ( _audioBufferLock )
			{
				audioWait = AudioWait;
				AudioWait = false;
				_audioRequired.Signal();
			}
		}

		public void WaitEpilogue( bool videoFrameWait, bool audioWait )
		{
			lock ( _audioBufferLock )
			{
				AudioWait = audioWait;
			}

			lock ( _videoFrameLock )
			{
				VideoFrameWait = videoFrameWait;
				_videoFrameAvailable.Signal();
			}
		}

		public bool TryTakeFrame()
		{
			lock ( _videoFrameLock )
			{
				if ( VideoFramePending <= 0 )
					return false;

				TakeFrame();
				return true;
			}
		}

		private void TakeFrame()
		{
			Drain( _videoFrameAvailable );
			VideoFramePending--;
			_videoFrameRequired.Signal();
		}

		public bool WaitFrameStart( MainThreadQueue mainThread )
		{
			Monitor.Enter( _videoFrameLock );
			try
			{
				if ( !VideoFrameWait && VideoFramePending <= 0 )
					return false;

				_videoFrameRequired.Signal();

				if ( VideoFrameWait && VideoFramePending <= 0 )
				{
					Drain( _videoFrameAvailable );
					Monitor.Exit( _videoFrameLock );
					try
					{
						if ( !WaitVideoFrameAvailable( mainThread ) )
							return false;
					}
					finally
					{
						Monitor.Enter( _videoFrameLock );
					}
				}

				if ( VideoFramePending <= 0 )
					return false;

				TakeFrame();
				return true;
			}
			finally
			{
				Monitor.Exit( _videoFrameLock );
			}
		}

		private bool WaitVideoFrameAvailable( MainThreadQueue mainThread )
		{
			long start = Stopwatch.GetTimestamp();

			while ( true )
			{
				mainThread?.RunPending();

				int remaining = SyncWaitMilliseconds - (int)Stopwatch.GetElapsedTime( start ).TotalMilliseconds;
				if ( remaining <= 0 || !_videoFrameAvailable.Wait( remaining ) )
					return false;

				lock ( _videoFrameLock )
				{
					if ( VideoFramePending > 0 || !VideoFrameWait )
						return true;
				}
			}
		}

		public void SetVideoSync( bool wait )
		{
			lock ( _videoFrameLock )
			{
				if ( wait == VideoFrameWait )
					return;

				VideoFrameWait = wait;
				_videoFrameAvailable.Signal();
			}
		}

		public void SetAudioSync( bool wait )
		{
			lock ( _audioBufferLock )
			{
				AudioWait = wait;
				_audioRequired.Signal();
			}
		}

		public async Task ProduceAudioAsync( int audioSamples, CancellationToken token )
		{
			if ( audioSamples <= 0 )
				return;

			lock ( _audioBufferLock )
			{
				_audioSamplesPending += audioSamples;
			}

			while ( true )
			{
				lock ( _audioBufferLock )
				{
					if ( !AudioWait || AudioHighWater <= 0 || _audioSamplesPending < AudioHighWater )
						return;
				}

				await _audioRequired.WaitAsync( SyncWaitMilliseconds, token );
			}
		}

		public void ConsumeAudio( int audioSamples )
		{
			if ( audioSamples > 0 )
			{
				lock ( _audioBufferLock )
				{
					_audioSamplesPending = Math.Max( 0, _audioSamplesPending - audioSamples );
				}
			}

			_audioRequired.Signal();
		}

		private static void Drain( SemaphoreSlim signal )
		{
			while ( signal.Wait( 0 ) ) { }
		}
	}
}
