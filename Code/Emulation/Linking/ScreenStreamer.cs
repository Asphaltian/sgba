using System.Collections.Concurrent;
using System.Threading;

namespace Emulotl;

public sealed class ScreenStreamer
{
	private sealed class Capture( long frame, int screens )
	{
		public readonly long Frame = frame;
		public readonly byte[][] Screens = new byte[screens][];
		public int Remaining = screens;
	}

	private const int MaxQueuedCaptures = 3;

	private readonly ScreenEncoder _encoder;
	private readonly Action<LinkAvPacket> _send;
	private readonly ConcurrentQueue<Capture> _captures = new();
	private long _frame;
	private int _isEncoding;
	private int _restartPending;

	public ScreenStreamer( SystemProfile profile, Action<LinkAvPacket> send )
	{
		_encoder = new ScreenEncoder( profile.Screens );
		_send = send;
	}

	public void Restart() => Interlocked.Exchange( ref _restartPending, 1 );

	public void Send( IReadOnlyList<IVideoOutput> screens )
	{
		var capture = new Capture( _frame++, screens.Count );
		for ( int i = 0; i < screens.Count; i++ )
		{
			int index = i;
			screens[index].CaptureScreenshotAsync( pixels =>
			{
				capture.Screens[index] = pixels;
				if ( Interlocked.Decrement( ref capture.Remaining ) == 0 )
					Enqueue( capture );
			} );
		}
	}

	private void Enqueue( Capture capture )
	{
		if ( capture.Screens.Any( screen => screen is null ) )
			return;

		_captures.Enqueue( capture );
		while ( _captures.Count > MaxQueuedCaptures && _captures.TryDequeue( out _ ) ) { }

		if ( Interlocked.Exchange( ref _isEncoding, 1 ) == 0 )
			_ = GameTask.RunInThreadAsync( EncodePending );
	}

	private void EncodePending()
	{
		do
		{
			try
			{
				while ( _captures.TryDequeue( out Capture capture ) )
				{
					if ( Interlocked.Exchange( ref _restartPending, 0 ) != 0 )
						_encoder.Restart();
					_send( new LinkAvPacket { Frame = capture.Frame, Video = _encoder.Encode( capture.Screens ) } );
				}
			}
			finally
			{
				Interlocked.Exchange( ref _isEncoding, 0 );
			}
		}
		while ( !_captures.IsEmpty && Interlocked.Exchange( ref _isEncoding, 1 ) == 0 );
	}
}
