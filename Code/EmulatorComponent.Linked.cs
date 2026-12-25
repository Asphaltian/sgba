using System.Threading.Tasks;
using Sandbox.Rendering;

namespace Emulotl;

public sealed partial class EmulatorComponent
{
	private const float ClientHostTimeoutSeconds = 2f;
	private const int StateRewarmFrames = 2;

	private IConsoleLink _link;
	private LinkedSession _linkSession;
	private byte[] _linkedRom;
	private bool _linkedClient;
	private bool _clientSaveSent;
	private IReadOnlyList<IVideoOutput> _presenters = [];
	private ScreenDecoder _clientScreens;
	private StateDecoder _clientState;
	private RealTimeSince _timeSinceClientPacket;

	private bool IsLinkedHost => _linkSession != null;
	public bool IsLinked => IsLinkedHost || _linkedClient;

	private IEmulatorCore LocalCore => _linkSession?.Local?.Core ?? Core;

	public void BeginLinkedHost()
	{
		if ( IsLinked || Profile is not { HasLink: true } )
			return;

		_linkedRom = ReadRomBytes();
		if ( _linkedRom == null )
			return;

		IEmulatorCore core = DetachSoloCore();
		_link = Profile.CreateLink();
		var session = new LinkedSession( _link );
		if ( core == null )
		{
			core = CreateLinkedCore( slot: 0, NetworkManager.Current?.LocalPlayer?.DisplayName, ReadSave() );
			InitScreens( core, ComputeAutoScale(), CurrentDisplayOptions() );
		}

		session.Attach( new LinkedConsole( core, slot: 0 ) );
		ScreenTextures = [.. core.Screens.Select( screen => screen.OutputTexture )];
		_appliedReproduceClassicFeel = GamePreferences.ReproduceClassicFeel;
		StartAudioStream();

		ResetVideoClock();
		_inputCooldown = 2;
		session.Start();
		_linkSession = session;
		IsReady = true;
	}

	private IEmulatorCore DetachSoloCore()
	{
		_starts++;
		EmulatorCoreThread thread = _coreThread;
		_coreThread = null;
		if ( thread == null )
			return null;

		thread.End();
		EnterCore( thread.Core );
		_coreGate.Release();
		return thread.Core;
	}

	private void ReconcileLinkedMode()
	{
		if ( IsLinked )
			return;

		if ( NetworkManager.Current is { Mode: SessionMode.Linked, State: SessionState.InGame } net )
			net.Link.BeginLinkedPlay();
	}

	public void PrepareLinkedClient( GameEntry rom ) => SetRom( rom );

	public void BeginLinkedClient()
	{
		if ( IsLinked || Rom is null )
			return;

		TearDownCore();
		StartPresenters();
		_clientSaveSent = false;
		_clientState = new StateDecoder();
		_timeSinceClientPacket = 0;
		_linkedClient = true;
		IsReady = true;
	}

	private void StartPresenters()
	{
		_presenters = Profile.CreatePresenter();
		_clientScreens = new ScreenDecoder( Profile.Screens );
		ApplyPresenterDisplaySettings();
		foreach ( IVideoOutput screen in _presenters )
			ShowScreen( screen );
		ScreenTextures = [.. _presenters.Select( screen => screen.OutputTexture )];
		StartAudioStream();
	}

	private void StopPresenters()
	{
		foreach ( IVideoOutput screen in _presenters )
			DisposeScreen( screen );
		_presenters = [];
		_clientScreens = null;
		_clientState = null;
		_clientMicrophone = null;
		ScreenTextures = [];
	}

	private void ApplyPresenterDisplaySettings()
	{
		DisplayOptions display = CurrentDisplayOptions();
		foreach ( IVideoOutput screen in _presenters )
			screen.ApplyDisplayOptions( display );
		_appliedReproduceClassicFeel = GamePreferences.ReproduceClassicFeel;
	}

	private void ApplyClientDisplaySettings()
	{
		if ( _appliedReproduceClassicFeel != GamePreferences.ReproduceClassicFeel )
			ApplyPresenterDisplaySettings();
	}

	public void ResumeSoloAfterHostLost()
	{
		byte[] state = _clientState?.State;
		bool wasPaused = _paused;

		NetworkManager.Current?.Leave();
		RestartSoloWithState( state, wasPaused );
	}

	public void ContinueSoloFromLinkedClient()
	{
		if ( _linkedClient )
			RestartSoloWithState( _clientState?.State, _paused );
		else if ( Rom is not null )
			Restart( Rom );
	}

	public void ContinueSoloFromLinkedHost()
	{
		if ( IsLinkedHost )
			RestartSoloWithState( CaptureLocalState(), _paused );
	}

	private void RestartSoloWithState( byte[] state, bool wasPaused )
	{
		Restart( Rom, state );
		if ( wasPaused )
			SetPaused( true );
	}

	private byte[] CaptureLocalState()
	{
		LinkedConsole console = _linkSession.Local;
		console.Enter();
		try
		{
			return console.Core.SaveState( null );
		}
		catch ( Exception e )
		{
			EmuLog.Write( LogCategory.State, LogLevel.Warn, $"Failed to capture the host's state: {e.Message}" );
			return null;
		}
		finally
		{
			console.Exit();
		}
	}

	private void LoadStateBytes( byte[] data, bool renderFrame )
	{
		RunOnCoreThread( core =>
		{
			core.LoadState( data );
			if ( !renderFrame )
				return;

			for ( int i = 0; i < StateRewarmFrames; i++ )
				core.RunFrame();
			_videoFramePending = true;
		} );
	}

	public void EndLinkedMode()
	{
		if ( !IsLinked && !_spectating )
			return;

		if ( IsLinkedHost )
		{
			_linkSession.Stop();
			SaveLocalConsole();
			foreach ( LinkedConsole console in _linkSession.Consoles )
				DisposeScreens( console.Core );
			_linkSession = null;
			_link = null;
			_linkedRom = null;
			ScreenTextures = [];
		}
		else
		{
			StopPresenters();
			_linkedClient = false;
			_spectating = false;
		}

		StopAudioStream();
		IsReady = false;
	}

	private void SaveLocalConsole()
	{
		if ( _linkSession.Local?.Core.SaveData is { Data.Length: > 0 } save )
			PersistSave( save.Data );
	}

	public void SyncLinkedHostSlots( IReadOnlyList<int> activeSlots )
	{
		if ( !IsLinkedHost )
			return;

		foreach ( LinkedConsole console in _linkSession.Consoles.ToArray() )
		{
			if ( !console.IsLocal && !activeSlots.Contains( console.Slot ) )
				RemoveConsole( console );
		}
	}

	public void OnRemoteSave( int slot, LinkSavePacket packet )
	{
		if ( !IsLinkedHost || slot <= 0 )
			return;

		if ( _linkSession.Find( slot ) is { } previous )
			RemoveConsole( previous );

		NetworkManager net = NetworkManager.Current;
		string name = net.Players.FirstOrDefault( player => player.Slot == slot )?.DisplayName;
		IEmulatorCore core = CreateLinkedCore( slot, name, packet.SaveData );
		InitScreens( core, scale: 1, default );
		foreach ( IVideoOutput screen in core.Screens )
			screen.RawPreview = true;

		_linkSession.Attach( new LinkedConsole( core, slot )
		{
			Streamer = new ScreenStreamer( Profile, video => net.Link.SendAv( slot, video ) )
		} );
	}

	public void OnRemoteInput( int slot, LinkInputPacket packet ) =>
		_linkSession?.Find( slot )?.SetInput( packet.Buttons, packet.Touch );

	private IEmulatorCore CreateLinkedCore( int slot, string playerName, byte[] saveData )
	{
		IEmulatorCore core = Profile.CreateCore();
		core.SetPlayerName( playerName );
		core.LoadRom( _linkedRom );
		if ( saveData is { Length: > 0 } )
			core.SaveData.Load( saveData );
		_link.Prepare( core, slot );
		core.Reset();
		return core;
	}

	private void RemoveConsole( LinkedConsole console )
	{
		_linkSession.Detach( console );
		DisposeScreens( console.Core );
	}

	public void OnRemoteState( LinkStatePacket packet ) => _clientState?.Decode( packet.Length, packet.Data );

	public void OnRemoteAv( LinkAvPacket packet )
	{
		if ( !_linkedClient )
			return;

		_timeSinceClientPacket = 0;
		ReceiveAv( packet );
		PersistSave( packet.SaveData );
		UpdateRumble( packet.Rumble );
	}

	private void ReceiveAv( LinkAvPacket packet )
	{
		PlayPacketAudio( packet );
		if ( packet.Video is { Length: > 0 } video )
			_clientScreens.Decode( packet.Frame, video );
	}

	private void PresentClientVideo()
	{
		if ( _clientScreens is not { HasNewFrame: true } )
			return;

		for ( int i = 0; i < _presenters.Count; i++ )
			_presenters[i].PresentExternalFrame( _clientScreens.TakeScreen( i ) );
	}

	private void PersistSave( byte[] saveData )
	{
		if ( saveData is not { Length: > 0 } )
			return;

		try { FileSystem.Data.Save( _savePath, saveData ); }
		catch ( Exception e ) { EmuLog.Write( LogCategory.Core, LogLevel.Warn, $"Save write failed: {e.Message}" ); }
	}

	private void PlayPacketAudio( LinkAvPacket packet )
	{
		if ( packet.Audio is not { Length: > 0 } audio || _audioStream == null )
			return;

		if ( _audioStream.QueuedSampleCount <= Profile.AudioSamplesPerFrame * AudioHighWaterFrames )
			_audioStream.WriteData( audio );
	}

	private void TickLinkedClient()
	{
		if ( NetworkManager.Current is not { } net )
			return;

		if ( !_clientSaveSent )
		{
			net.Link.SendSave( ReadSave() );
			_clientSaveSent = true;
		}

		net.Link.SendInput( ReadInputKeysActive(), ReadTouchState() );
		SendClientMicrophone( net.Link );
	}

	private void TickLinkedHost()
	{
		LinkedConsole local = _linkSession.Local;
		local.SetInput( ReadInputKeysActive(), ReadTouchState() );
		UpdateRumble( local.Core.Rumble );

		if ( IsLinkVideoFrameDue() )
		{
			AdvanceLinkVideoClock();
			_linkSession.GrantFrame();
		}

		_linkSession.RunMainThreadWork( _nextVideoFrameDue - _videoClock.Elapsed.TotalSeconds );
	}

	private bool IsLinkVideoFrameDue()
	{
		if ( _videoClock == null )
			ResetVideoClock();

		return _nextVideoFrameDue <= 0 || _videoClock.Elapsed.TotalSeconds >= _nextVideoFrameDue;
	}

	private void AdvanceLinkVideoClock()
	{
		double now = _videoClock.Elapsed.TotalSeconds;
		if ( _nextVideoFrameDue <= 0 || now - _nextVideoFrameDue > _frameTime * MaxPendingFrames )
			_nextVideoFrameDue = now + _frameTime;
		else
			_nextVideoFrameDue += _frameTime;
	}

	private void PresentLinkedHost()
	{
		foreach ( LinkedConsole console in _linkSession.Consoles )
		{
			if ( console.IsLocal )
				PresentLocalConsole( console );
			else
				StreamConsole( console );
		}
	}

	private void PresentLocalConsole( LinkedConsole console )
	{
		CaptureSpectatorVideo( console.Core.Screens );
		if ( UploadNewFrame( console ) )
			_spectatorCapturePending = true;

		while ( console.TryDequeueFrame( out LinkAvPacket frame ) )
		{
			PlayPacketAudio( frame );
			SendSpectatorAudio( frame.Audio );
			PersistSave( frame.SaveData );
		}
	}

	private void StreamConsole( LinkedConsole console )
	{
		LinkedMode link = NetworkManager.Current.Link;
		while ( console.TryDequeueFrame( out LinkAvPacket frame ) )
			link.SendAv( console.Slot, frame );

		SendMicrophoneState( link, console );

		if ( console.TakeState() is { } state )
			_ = SendStateAsync( link, console, state );

		if ( console.HasUploadedFrame )
		{
			console.HasUploadedFrame = false;
			console.Streamer.Send( console.Core.Screens );
		}

		if ( !UploadNewFrame( console ) )
			return;

		console.HasUploadedFrame = true;
		_linkSession.AcceptFrame( console );
	}

	private static async Task SendStateAsync( LinkedMode link, LinkedConsole console, byte[] state )
	{
		await GameTask.RunInThreadAsync( () =>
		{
			lock ( console.StateEncoder )
			{
				(int length, byte[] data) = console.StateEncoder.Encode( state );
				link.SendState( console.Slot, new LinkStatePacket( length, data ) );
			}
		} );
	}

	private static bool UploadNewFrame( LinkedConsole console )
	{
		long frame = console.FrameCount;
		if ( frame == console.UploadedFrame )
			return false;

		console.UploadedFrame = frame;
		foreach ( IVideoOutput screen in console.Core.Screens )
			screen.UploadAndBuildCommandList();
		return true;
	}

	private byte[] ReadRomBytes()
	{
		try
		{
			return Rom.FileSystem.ReadAllBytes( Rom.Path ).ToArray();
		}
		catch ( Exception e )
		{
			EmuLog.Write( LogCategory.Core, LogLevel.Error, $"Failed to read {Rom.Path}: {e.Message}" );
			return null;
		}
	}

	private byte[] ReadSave() =>
		FileSystem.Data.FileExists( _savePath ) ? FileSystem.Data.ReadAllBytes( _savePath ).ToArray() : [];
}
