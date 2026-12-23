using Emulotl.Gba;

namespace Emulotl;

public sealed partial class EmulatorComponent
{
	private bool _spectating;
	private bool _spectatorCapturePending;
	private long _spectatorFrame;

	public void BeginSpectating()
	{
		if ( IsLinked || _spectating )
			return;

		TearDownCore();
		Profile = GbaSystem.Profile;
		StartClientPresenter();
		_spectating = true;
		IsReady = true;
		ApplyGameplayCursor();
	}

	public void OnSpectatorAvPacket( LinkCableAvPacket packet )
	{
		if ( _spectating )
			EnqueueClientAv( packet );
	}

	private void SendSpectatorAudio( short[] audio, int samples )
	{
		if ( samples > 0 && NetworkManager.Current is { HasSpectators: true } net )
			net.SendToSpectators( new LinkCableAvPacket { Audio = audio, AudioSamples = samples } );
	}

	private void CaptureSpectatorVideo( IVideoOutput screen )
	{
		NetworkManager net = NetworkManager.Current;
		bool hasSpectators = net?.HasSpectators == true;
		bool isCaptureDue = hasSpectators && _spectatorCapturePending;
		screen.RawPreview = hasSpectators;
		_spectatorCapturePending = false;
		if ( isCaptureDue )
			SendSpectatorVideo( screen, net, ++_spectatorFrame );
	}

	private static void SendSpectatorVideo( IVideoOutput screen, NetworkManager net, long frame )
	{
		screen.CaptureScreenshotAsync( video => net.SendToSpectators( new LinkCableAvPacket { Frame = frame, Video = video } ) );
	}
}
