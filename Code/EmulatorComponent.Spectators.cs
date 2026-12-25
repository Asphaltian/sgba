namespace Emulotl;

public sealed partial class EmulatorComponent
{
	private bool _spectating;
	private bool _spectatorCapturePending;
	private int _spectatorCount;
	private ScreenStreamer _spectatorStreamer;

	public void BeginSpectating( string systemId )
	{
		if ( IsLinked || _spectating )
			return;

		TearDownCore();
		Profile = SystemRegistry.ById( systemId );
		StartPresenters();
		_spectating = true;
		IsReady = true;
		ApplyGameplayCursor();
	}

	public void OnSpectatorAv( LinkAvPacket packet )
	{
		if ( _spectating )
			ReceiveAv( packet );
	}

	private static void SendSpectatorAudio( short[] audio )
	{
		if ( audio is { Length: > 0 } )
			NetworkManager.Current?.SendToSpectators( new LinkAvPacket { Audio = audio } );
	}

	private void SendSpectatorAudio( in FramePacket frame )
	{
		if ( NetworkManager.Current is { HasSpectators: true } && frame.AudioSamples > 0 )
			SendSpectatorAudio( frame.Audio.AsSpan( 0, frame.AudioSamples * Profile.AudioChannels ).ToArray() );
	}

	private void CaptureSpectatorVideo( IReadOnlyList<IVideoOutput> screens )
	{
		NetworkManager net = NetworkManager.Current;
		int spectators = net is { HasSpectators: true } ? net.Spectators.Count : 0;
		foreach ( IVideoOutput screen in screens )
			screen.RawPreview = spectators > 0;

		if ( spectators > 0 )
		{
			_spectatorStreamer ??= new ScreenStreamer( Profile, net.SendToSpectators );
			if ( spectators > _spectatorCount )
				_spectatorStreamer.Restart();
			if ( _spectatorCapturePending )
				_spectatorStreamer.Send( screens );
		}

		_spectatorCount = spectators;
		_spectatorCapturePending = false;
	}
}
